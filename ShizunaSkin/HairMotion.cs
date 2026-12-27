using System;
using UnityEngine;

namespace ShizunaSkin;

// Four pitch controls below the skull. The upper lever moves the middle
// pivot, the last hinge bends only the very ends. No lateral spring.
internal sealed class HairMotion
{
    readonly Transform actor, pelvis, root, guide, middle, tip, tail;
    readonly Transform[] shoulderArc;
    readonly bool hela;
    readonly Vector3 middleMount, tipMount, tailMount;
    Vector3 previous;
    float lastHeight, slowPitch, moving, planarSpeed, running, slowTime;
    float filteredHeight, filteredDepth, filteredPitch, delayedSpeed, flex;
    internal float Speed { get; private set; }
    internal float OuterDrop { get; private set; }
    internal float LayerDrop { get; private set; }
    bool ready, runHeld, tucked;
    Spring upper, bend, trail, ends;
    Spring rippleMid, rippleTip;
    float strideLevel, rippleEnd;

    struct Spring
    {
        public float angle;
        float rate;
        public void Advance(float target,float frequency,float damping,float dt)
        {
            rate+=((target-angle)*frequency-2*damping*rate)*frequency*dt;
            angle+=rate*dt;
        }
    }

    static float Fade(float t)
    {
        t=Math.Clamp(t,0,1);
        return t*t*(3-2*t);
    }

    static void Sort(ref int i,ref int j,ref float u,ref float v)
    {
        if(v>u){(i,j)=(j,i);(u,v)=(v,u);}
    }

    internal HairMotion(Transform actor,Vector3[] points,BoneWeight[] weights,string[] labels,
        ref Transform[] joints,ref Matrix4x4[] binds,Func<string,Transform,Vector3,Transform> attach,bool hela)
    {
        this.actor=actor;
        this.hela=hela;
        pelvis=joints[Array.IndexOf(labels,"Bip001 Pelvis")];
        int source=Array.IndexOf(labels,hela?"HelaHair":"HairA");
        root=joints[source];
        // The lengths must not inherit a second head update after LateUpdate.
        // Keep the scalp on the head, and parent only our helper joints here.
        guide=attach(hela?"HelaHairNape":"AgnesHairGuide",actor,Vector3.zero);
        FollowRoot();
        if(!hela){
            middle=joints[Array.IndexOf(labels,"HairB")];
            tip=joints[Array.IndexOf(labels,"HairC")];
            middleMount=middle.localPosition;
            tipMount=tip.localPosition;
            middle.SetParent(guide,false);
            tail=BindTail(Array.IndexOf(labels,"HairC"),points,weights,labels.Length,
                ref joints,ref binds,attach);
            return;
        }

        // Hela originally has one rigid influence below the scalp. Use the
        // existing pitch pivots and blend translation over a longer section.
        int first=joints.Length;
        Array.Resize(ref joints,first+3);
        Array.Resize(ref binds,first+3);
        var a=binds[source].inverse.MultiplyPoint3x4(Vector3.zero);
        var b=new Vector3(0,1.158f,-.17f);
        var c=new Vector3(0,.978f,-.266f);
        joints[first]=middle=attach("HelaHairMid",guide,b-a);
        middleMount=middle.localPosition;
        joints[first+1]=tip=attach("HelaHairTip",middle,c-b);
        joints[first+2]=guide;
        binds[first]=Matrix4x4.Translate(-b);
        binds[first+1]=Matrix4x4.Translate(-c);
        binds[first+2]=binds[source];
        for(int i=0;i<points.Length;i++){
            float y=points[i].y;
            var w=weights[i];
            if(y>=1.31f || w.m_BoneIndex0!=source || w.m_Weight2>0 || w.m_Weight3>0)continue;
            if(y<1.224f && w.m_Weight0!=1f)continue;
            if(y>1.09f){
                // Blend from the head to the actor below the short ribbons.
                int r=source,s=first+2,m=y>=1.224f?w.m_BoneIndex1:first;
                float bendWeight=Fade((1.224f-y)/.134f);
                float slide=Math.Clamp(Fade((1.31f-y)/.22f)-bendWeight,0,w.m_Weight0);
                float center=Math.Max(0,w.m_Weight0-bendWeight-slide);
                float other=w.m_Weight1+bendWeight;
                Sort(ref r,ref s,ref center,ref slide);
                Sort(ref s,ref m,ref slide,ref other);
                Sort(ref r,ref s,ref center,ref slide);
                weights[i]=new BoneWeight{m_BoneIndex0=r,m_BoneIndex1=s,m_BoneIndex2=m,
                    m_Weight0=center,m_Weight1=slide,m_Weight2=other};
                continue;
            }
            int from=first,to=first+1;
            float t=Fade((1.09f-y)/.224f);
            if(t>.5f){(from,to)=(to,from);t=1-t;}
            weights[i]=new BoneWeight{m_BoneIndex0=from,m_BoneIndex1=to,m_Weight0=1-t,m_Weight1=t};
        }
        tail=BindTail(first+1,points,weights,labels.Length,ref joints,ref binds,attach);
        tipMount=tip.localPosition;
        if(tail!=null)tailMount=tail.localPosition;
        shoulderArc=BindShoulders(source,first,Array.IndexOf(labels,"Bip001 Head"),
            points,weights,ref joints,ref binds,attach);
    }

    // Split the strongest weight between a joint and its helper at the
    // same pivot. Keep the other two influences and descending weight order.
    static BoneWeight Split(BoneWeight w,int slot,float fraction)
    {
        float a=w.m_Weight0*(1-fraction),b=w.m_Weight1,c=w.m_Weight2,d=w.m_Weight0*fraction;
        int ia=w.m_BoneIndex0,ib=w.m_BoneIndex1,ic=w.m_BoneIndex2,id=slot;
        Sort(ref ia,ref ib,ref a,ref b);Sort(ref ic,ref id,ref c,ref d);
        Sort(ref ia,ref ic,ref a,ref c);Sort(ref ib,ref id,ref b,ref d);
        Sort(ref ib,ref ic,ref b,ref c);
        return new BoneWeight{m_BoneIndex0=ia,m_BoneIndex1=ib,m_BoneIndex2=ic,m_BoneIndex3=id,
            m_Weight0=a,m_Weight1=b,m_Weight2=c,m_Weight3=d};
    }

    // The inside of each lock sweeps over the upper arm. Carry a single
    // smooth offset across the head, nape and mid-length skinning boundaries.
    static Transform[] BindShoulders(int source,int mid,int head,Vector3[] points,BoneWeight[] weights,
        ref Transform[] joints,ref Matrix4x4[] binds,Func<string,Transform,Vector3,Transform> attach)
    {
        int first=joints.Length;
        int[] drivers={head,source,mid};
        var arc=new Transform[drivers.Length];
        Array.Resize(ref joints,first+arc.Length);
        Array.Resize(ref binds,first+arc.Length);
        for(int i=0;i<arc.Length;i++){
            int driver=drivers[i];
            joints[first+i]=arc[i]=attach("HelaHairArc"+i,joints[driver],Vector3.zero);
            binds[first+i]=binds[driver];
        }
        for(int i=0;i<points.Length;i++){
            var w=weights[i];
            int slot=Array.IndexOf(drivers,w.m_BoneIndex0);
            if(slot<0 || w.m_Weight3>0 || (slot==0 && (w.m_BoneIndex1!=source || w.m_Weight1<=0)))continue;
            var p=points[i];
            float length=Fade((1.42f-p.y)/.096f)*Fade((p.y-.958f)/.285f);
            float side=Fade((Math.Abs(p.x)-.025f)/.105f)*Fade((p.z+.212f)/.144f);
            // The butterfly and ribbons share the nape joint. Fade to
            // zero just before their bind-space footprint.
            float amount=(length*side-.024f)/.976f;
            if(amount<=0)continue;
            weights[i]=Split(w,first+slot,amount/(3*w.m_Weight0));
        }
        return arc;
    }

    void ClearShoulders(float amount)
    {
        if(shoulderArc==null)return;
        // Only the inner layer rises. No lateral motion or extra rotation
        // is inherited by the tips. Undo the one-third share used at bind.
        float lift=.049f+.007f*Fade((delayedSpeed-3.6f)/1.75f);
        var offset=actor.TransformVector(new Vector3(0,lift,-.032f)*(3*amount));
        foreach(var joint in shoulderArc)
            joint.localPosition=joint.parent.InverseTransformVector(offset);
    }

    // Lower the lengths in actor space, keeping the existing shoulder
    // clearance and step response. The small rearward shift clears the bow.
    // Each child inherits the preceding shift. Always start at bind space.
    void DrapeHela(float amount)
    {
        middle.localPosition=middleMount+guide.InverseTransformVector(
            actor.TransformVector(new Vector3(0,-.010f,-.022f)*amount));
        tip.localPosition=tipMount+middle.InverseTransformVector(
            actor.TransformVector(new Vector3(0,-.008f,-.012f)*amount));
        if(tail!=null)tail.localPosition=tailMount+tip.InverseTransformVector(
            actor.TransformVector(new Vector3(0,-.013f,0)*amount));
    }

    Transform BindTail(int source,Vector3[] points,BoneWeight[] weights,int originals,
        ref Transform[] joints,ref Matrix4x4[] binds,Func<string,Transform,Vector3,Transform> attach)
    {
        int slot=joints.Length;
        if(slot<128){
            Array.Resize(ref joints,slot+1);
            Array.Resize(ref binds,slot+1);
        }else{
            // Agnes fills the palette. Reuse an unreferenced helper slot only.
            // The actual skirt nodes and all their simulation data stay intact.
            var used=new bool[slot];
            foreach(var w in weights){
                if(w.m_Weight0>0)used[w.m_BoneIndex0]=true;
                if(w.m_Weight1>0)used[w.m_BoneIndex1]=true;
                if(w.m_Weight2>0)used[w.m_BoneIndex2]=true;
                if(w.m_Weight3>0)used[w.m_BoneIndex3]=true;
            }
            slot=Array.IndexOf(used,false,originals);
            if(slot<0)return null;
        }
        var pivot=hela?new Vector3(0,.899f,-.255f):new Vector3(0,.868f,-.325f);
        var parent=binds[source].inverse.MultiplyPoint3x4(Vector3.zero);
        var joint=attach("HairEnd",tip,pivot-parent);
        joints[slot]=joint;
        binds[slot]=Matrix4x4.Translate(-pivot);
        float start=hela?.968f:.930f;
        for(int i=0;i<points.Length;i++){
            var w=weights[i];
            if(points[i].y>=start || w.m_BoneIndex0!=source || w.m_Weight3>0)continue;
            // Split the dominant influence only, preserving Agnes's two
            // existing vertical offsets. Insert into descending order.
            float t=Fade((start-points[i].y)/(2*(start-pivot.y)));
            weights[i]=Split(w,slot,t);
        }
        return joint;
    }

    void FollowRoot()
    {
        guide.localPosition=actor.InverseTransformPoint(root.position);
        guide.localRotation=Quaternion.Inverse(actor.rotation)*root.rotation;
    }

    void ResetBends(Vector3 anchor,float pitch)
    {
        upper=bend=trail=ends=default;
        rippleMid=rippleTip=default;
        rippleEnd=0;
        filteredHeight=anchor.y;
        filteredDepth=anchor.z;
        filteredPitch=slowPitch=pitch;
        Speed=moving=delayedSpeed=flex=0;
    }

    internal void Reset()
    {
        ready=false;
        OuterDrop=LayerDrop=0;
        FollowRoot();
        middle.localRotation=tip.localRotation=Quaternion.identity;
        if(tail!=null)tail.localRotation=Quaternion.identity;
        middle.localPosition=middleMount;
        tip.localPosition=tipMount;
        if(hela && tail!=null)tail.localPosition=tailMount;
        ClearShoulders(0);
    }

    // Hold the state across brief gaps between movement ticks. Head yaw,
    // shoulder banking and the amount of forward lean are not run signals.
    void TrackRun(float speed,float hip,float height,float dt)
    {
        if(hip<.53f || height<hip+.10f)tucked=true;
        else if(hip>.62f && height>hip+.22f)tucked=false;
        if(tucked){
            // Exclude travel during a roll from the next run decision.
            planarSpeed=slowTime=0;
            runHeld=false;
        }else{
            planarSpeed+=(speed-planarSpeed)*(1-MathF.Exp(-14*dt));
            slowTime=planarSpeed<1.5f ? Math.Min(.07f,slowTime+dt) : 0;
            if(slowTime>=.07f)runHeld=false;
            else if(planarSpeed>=2.05f)runHeld=true;
        }
        float rate=runHeld ? 7f : (tucked ? -16f : -7f);
        running=Math.Clamp(running+dt*rate,0,1);
        // Let the last bend settle after the horizontal lock has released.
        flex=Math.Clamp(flex+dt*(runHeld?7f:(tucked?-16f:-1.9f)),0,1);
    }

    internal void Step(float dt,float sway,float fallback=0)
    {
        var up=actor.up;
        var pos=actor.position;
        float scale=Math.Max(.01f,Math.Abs(actor.lossyScale.y));
        var delta=(pos-previous)/scale;
        var anchor=actor.InverseTransformPoint(root.position);
        float height=anchor.y;
        float upright=Vector3.Dot(root.up,up);
        float pitch=MathF.Atan2(-Vector3.Dot(root.forward,up),upright)*57.29578f;
        // Fade back to the existing tucked pose on a roll, without carrying
        // its rotation or displacement into the next stride.
        float hip=Vector3.Dot(pelvis.position-pos,up)/scale;
        float tall=Fade((hip-.53f)/.19f);
        float active=tall*Fade((upright-.20f)/.35f);
        if(!ready || dt>.5f || delta.sqrMagnitude>2.25f){
            ResetBends(anchor,pitch);
            planarSpeed=running=slowTime=0;
            runHeld=tucked=false;
            ready=true;
        }else if(dt>0){
            // Movement can arrive on fewer ticks than the renderer. Filter
            // before limiting drag so high frame rates don't lose the lift.
            float raw=Vector3.Dot(delta,actor.forward)/dt;
            float lateral=Vector3.Dot(delta,actor.right)/dt;
            dt=Math.Min(dt,.10f);
            // Extract footfalls in actor space. Bias towards the pelvis
            // so a nod or a delayed update of the head is a weak input.
            float stride=.65f*hip+.35f*height;
            if(!runHeld)strideLevel=stride;
            TrackRun(MathF.Sqrt(raw*raw+lateral*lateral),hip,height,dt);
            Speed+=(raw-Speed)*(1-MathF.Exp(-25*dt));
            moving=Math.Clamp(Math.Max(moving-dt*2,Speed*.5f),0,1);
            if(active<=0 && running==0)ResetBends(anchor,pitch);
            // Forward drag opens the hair. A rising head leaves the ends
            // behind, so a stride supplies its own rhythm even at fixed speed.
            float wind=Math.Clamp((Speed-.35f)/3.25f,0,1)+.40f*Math.Clamp((Speed-3.6f)/2.7f,0,1);
            float bounce=Math.Clamp((lastHeight-height)/dt,-1.5f,1.5f)*Math.Min(1,wind);
            float lean=Fade((pitch-18)/35);
            // Hela's mount already tilts into the sprint. Agnes needs more
            // clearance at the middle over the raised back of her skirt.
            float lift=(hela?17*(1-.53f*lean):14.5f*(1-.12f*lean))*wind;
            float curl=hela?1.35f-.73f*lean:1.30f-.33f*lean;
            float amount=Fade(flex);
            // Lag the vertical bounce more than the change in posture.
            filteredHeight+=(height-filteredHeight)*(1-MathF.Exp(-12*dt));
            float posture=1-MathF.Exp(-24*dt);
            filteredDepth+=(anchor.z-filteredDepth)*posture;
            filteredPitch+=(pitch-filteredPitch)*posture;
            // A difference of two filtered speeds gives a bounded acceleration
            // signal without differentiating single-frame position samples.
            float acceleration=Math.Clamp((Speed-delayedSpeed)/1.6f,-.65f,1);
            delayedSpeed+=(Speed-delayedSpeed)*(1-MathF.Exp(-10*dt));
            int steps=(int)MathF.Ceiling(dt*120);
            float h=dt/steps;
            float follow=1-MathF.Exp(-8*h);
            // A sustained posture change shifts the baseline without lift.
            float settle=1-MathF.Exp(-11*h);
            float finish=1-MathF.Exp(-19*h);
            for(int i=0;i<steps;i++){
                slowPitch+=(pitch-slowPitch)*follow;
                upper.Advance((hela?1.3f:2.2f)*wind+1.8f*acceleration,26,.90f,h);
                float drive=amount*((hela?1.3f:3f)*wind+3.2f*acceleration-2.4f*bounce);
                bend.Advance(lift+5.7f*bounce+drive,18,.71f+amount*(hela?.14f:.025f),h);
                // Gravity has its largest moment when the hair streams out
                // horizontally. Limit the bend over the raised skirt.
                float gravity=MathF.Sin(Math.Clamp(pitch+bend.angle,0,90)*.017453293f);
                float drop=(hela?12:9)*gravity;
                float pull=amount*(2.2f*acceleration-3*bounce-drop);
                trail.Advance(bend.angle*curl+8*bounce+pull,13,.60f+amount*(hela?.20f:.05f),h);
                ends.Advance(trail.angle-(hela?10:13)*gravity+2*acceleration,
                    hela?12:11,hela?.76f:.56f,h);
                // Pass a small vertical pulse down the existing hinges.
                // Limit the input before filtering stepped animation samples.
                float pulse=runHeld ? Math.Clamp((stride-strideLevel)/.036f,-1.25f,1.25f) : 0;
                strideLevel+=(stride-strideLevel)*settle;
                rippleMid.Advance(pulse,23,.88f,h);
                rippleTip.Advance(rippleMid.angle,22,.82f,h);
                rippleEnd+=(rippleTip.angle-rippleEnd)*finish;
            }
        }
        previous=pos;
        lastHeight=height;
        // The tips retain more momentum when straightening up. Bound the
        // difference between bends to avoid a kink or a rigid upturned end.
        float steady=Fade(running);
        float weight=Fade(flex);
        active=Math.Max(active,steady)*Fade(moving*2);
        float lag=Math.Clamp(slowPitch-pitch,-12,24)*moving;
        float heave=steady*Math.Clamp(filteredHeight-height,-.04f,.04f);
        float pitchLag=steady*Math.Clamp(filteredPitch-pitch,-4,4);
        float mid=Math.Clamp(bend.angle+.38f*lag+.34f*pitchLag+48*heave,-.85f*weight,Math.Clamp(65-pitch,0,24));
        float end=Math.Clamp(trail.angle+.64f*lag+82*heave,Math.Max(-1-2.5f*weight,mid-12-7*weight),mid+12);
        float x=fallback+(mid-fallback)*active;
        float y=fallback*.65f+(end-mid-fallback*.65f)*active;
        var mount=middleMount;
        if(!hela){
            // Bend a little higher on the back during a stride. Rotating at
            // the original pivot pushes the upper strands into the shoulders.
            var offset=new Vector3(0,.055f*active,0);
            mount+=offset-Quaternion.Euler(mid,0,0)*offset;
        }
        // In a run use a fixed actor-local X and pitch only. There is no
        // compensating displacement on a moving head or on a previous frame.
        OuterDrop=0;
        if(steady==0){
            FollowRoot();
        }else{
            anchor.x=steady==1 ? 0 : anchor.x*(1-steady);
            // Allow at most a few centimetres of vertical compliance at
            // the nape. The head and the ornaments keep the unfiltered pose.
            float drag=steady*Math.Clamp(delayedSpeed/3.6f,0,1);
            // Forward lean already lifts the chain. Roll off the additional
            // lift gradually, in actor space, before the locks go horizontal.
            float lean=.70f*filteredPitch+.30f*slowPitch;
            float excess=Math.Clamp(lean+bend.angle-36,0,50);
            float lower=drag*(2.2f+.30f*excess+.42f*Math.Clamp(lean-57,0,20));
            if(!hela){
                // The central locks ride just above the flared train.
                // Spend most of the downward motion on the free outer layer.
                lower=drag*1.04f*Math.Clamp(lean-46,0,33);
                OuterDrop=drag*(.026f+.084f*Fade((lean+bend.angle-24)/36));
            }
            anchor.y+=Math.Clamp(heave*.82f+.009f*drag,-.023f,.034f);
            // Keep slack away from the raised arm without lifting the tips.
            anchor.z+=steady*Math.Clamp((filteredDepth-anchor.z)*.65f,-.012f,.012f)
                      -drag*(hela?.014f:.017f)-.0027f*Math.Min(lower,13);
            guide.localPosition=anchor;
            // The inside shoulder rises underneath the straightened hair.
            // Distribute a small lift at the nape, unwinding it below the
            // shoulder so the tips still point down at full sprint.
            float clearance=steady*(hela?6f:6f+5f*Fade((pitch-22f)/15f));
            var rotation=Quaternion.Euler(pitch+clearance,0,0);
            if(steady<1){
                var from=Quaternion.Inverse(actor.rotation)*root.rotation;
                rotation=Quaternion.Slerp(from,Quaternion.Euler(pitch,0,0),steady)
                         *Quaternion.Euler(clearance,0,0);
            }
            root.rotation=actor.rotation*rotation;
            float shoulder=steady*Math.Clamp(upper.angle+.15f*lag+.70f*pitchLag,-3,6.5f);
            guide.localRotation=rotation*Quaternion.Euler(shoulder-.65f*lower,0,0);
            x-=clearance+shoulder+.35f*lower;
            y-=clearance*.55f;
            sway*=1-steady;
        }
        // Use the same run envelope and horizontal lock as the main chain.
        float wave=steady*Fade((delayedSpeed-1.5f)/1.8f);
        // A downward stroke also swings inward. Leave room for Hela's
        // waist bow and the raised back of Agnes's skirt. Suppress the
        // downstroke as the torso first pitches forward into a sprint.
        float room=(hela?.65f:.32f)*(1-.78f*Fade((filteredPitch-25)/19));
        room*=1-Fade((filteredPitch-slowPitch-1.5f)/2);
        float Stroke(float value)
        {
            float rise=Math.Max(0,value);
            return wave*(room*value+(1-room)*rise*rise/(rise+.04f));
        }
        // Subtract each parent's pitch offset to preserve the delay.
        float midWave=2f*Stroke(rippleMid.angle);
        float tipWave=(hela?5.2f:4f)*Stroke(rippleTip.angle);
        float endWave=(hela?7f:6f)*Stroke(rippleEnd);
        middle.localRotation=Quaternion.Euler(x+midWave,0,sway);
        tip.localRotation=Quaternion.Euler(y+(tipWave-midWave),0,sway*.65f);
        if(tail!=null)tail.localRotation=Quaternion.Euler(weight*Math.Clamp(ends.angle-trail.angle,-14,9)+(endWave-tipWave),0,0);
        if(hela)DrapeHela(wave);
        else{
            middle.localPosition=mount;
            LayerDrop=.078f*wave;
            // At sprint speed the train slopes up behind the ends. Let
            // them fall just ahead of its crest, leaving the nape in place.
            float tuck=.016f*wave*Fade((delayedSpeed-3.6f)/1.9f);
            tip.localPosition=tipMount+middle.InverseTransformVector(
                actor.TransformVector(new Vector3(0,0,tuck)));
        }
        ClearShoulders(steady);
    }
}
