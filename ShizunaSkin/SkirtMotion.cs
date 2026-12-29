using System;
using System.Collections.Generic;
using UnityEngine;

namespace ShizunaSkin;

// Four horizontal rows of controls. All motion is expressed in the rest
// axes of the hips. Each vertex uses at most four adjacent transforms.
internal sealed class SkirtMotion
{
    internal float SprintLock { get; private set; }
    const int Sectors=16, Rows=4, Count=Sectors*Rows;
    const float Low=.075f, Pitch=.205f, Waist=.955f;
    struct Spring
    {
        public float value,velocity;
        public float Follow(float goal,float hz,float dt)
        {
            // Exact critically damped step, including frames slower than 30 Hz.
            float d=value-goal, c=velocity+hz*d, e=MathF.Exp(-hz*dt);
            value=goal+(d+c*dt)*e;
            velocity=(velocity-hz*c*dt)*e;
            return value;
        }
    }
    sealed class Sector
    {
        public Transform joint;
        public float left,right,back,total,softness,lateral,side;
        public Spring tilt;
        public float push,retained;
        public Vector3 scale,offset,plane;
        public Quaternion angle;
        public float height;
        public float Distance(Vector3 p)=>height+plane.x*p.x+plane.y*p.y+plane.z*p.z;
    }
    readonly Sector[] cells=new Sector[Count+1];
    readonly Transform[] rows=new Transform[Rows];
    readonly float[] depth=new float[Rows];
    // The last slot represents the fixed waistband.
    struct Point
    {
        public Vector3 p;
        public int a,b,c,d;
        public float wa,wb,wc,wd;
        public void Contact(Sector[] cells)
        {
            var A=cells[a];var B=cells[b];var C=cells[c];var D=cells[d];
            float need=.012f-(wa*A.Distance(p)+wb*B.Distance(p)+wc*C.Distance(p)+wd*D.Distance(p));
            if(need<=0)return;
            // Distribute the correction using the same weights as GPU skinning.
            float k=need/(wa*wa+wb*wb+wc*wc+wd*wd);
            A.push=Math.Max(A.push,wa*k);B.push=Math.Max(B.push,wb*k);
            C.push=Math.Max(C.push,wc*k);D.push=Math.Max(D.push,wd*k);
        }
    }
    Point[] points;
    float seamY;
    Spring fold,air,side,sprint;
    bool ready;
    bool fastPoseReady;
    float fastCaptureTime;
    Quaternion fastRelative;
    Vector3 last;
    float lastStride;
    static float Sat(float t)=>Math.Clamp(t,0f,1f);
    static float Smooth(float x){x=Sat(x);return x*x*(3-2*x);}
    static float Weight(BoneWeight w,int id)=>
        (w.m_BoneIndex0==id?w.m_Weight0:0)+(w.m_BoneIndex1==id?w.m_Weight1:0)+
        (w.m_BoneIndex2==id?w.m_Weight2:0)+(w.m_BoneIndex3==id?w.m_Weight3:0);

    public void Bind(Vector3[] p,BoneWeight[] weights,string[] labels,ref Transform[] joints,
        ref Matrix4x4[] binds,Transform hip,Func<string,Transform,Vector3,Transform> attach)
    {
        int start=joints.Length;
        int l=Array.IndexOf(labels,"FrontL"),r=Array.IndexOf(labels,"FrontR");
        int t=Array.IndexOf(labels,"Train"),h=Array.IndexOf(labels,"Bip001 Pelvis");
        var bind=binds[h];
        var pivot=bind.inverse.MultiplyPoint3x4(Vector3.zero);
        var neutral=Matrix4x4.Translate(-pivot);
        seamY=Low+Pitch-pivot.y;
        Array.Resize(ref joints,start+Count);
        Array.Resize(ref binds,start+Count);
        for(int row=0;row<Rows;row++){
            rows[row]=attach("Drape"+row,hip,Vector3.zero);
            rows[row].localRotation=bind.rotation;
        }
        for(int k=0;k<Count;k++){
            var bone=attach("Hem"+k,rows[k/Sectors],Vector3.zero);
            joints[start+k]=bone;binds[start+k]=neutral;
            float side=MathF.Sin(k*(2*MathF.PI/Sectors));
            cells[k]=new Sector{joint=bone,softness=1f-.28f*(k/Sectors),lateral=side*side*side*side,side=side};
        }
        cells[Count]=new Sector();
        var samples=new List<Point>(7800);
        int Index(int id)=>id==Count?h:start+id;
        for(int i=0;i<p.Length;i++){
            var source=weights[i];
            float wl=Weight(source,l),wr=Weight(source,r),wt=Weight(source,t);
            if(wl+wr+wt<.00001f||p[i].y>=Waist)continue;
            var q=p[i]-pivot;
            float phi=MathF.Atan2(q.x,q.z)*Sectors/(2*MathF.PI);
            if(phi<0)phi+=Sectors;
            int u=(int)phi%Sectors,v=(u+1)%Sectors;
            float fx=phi-MathF.Floor(phi);
            int row=Math.Clamp((int)((p[i].y-Low)/Pitch),0,Rows-1);
            float bottom=Low+row*Pitch;
            bool upper=row==Rows-1;
            float fy=Sat((p[i].y-bottom)/(upper?Waist-bottom:Pitch));
            int a=row*Sectors+u,b=row*Sectors+v;
            int c=upper?Count:a+Sectors,d=upper?Count:b+Sectors;
            float wa=(1-fx)*(1-fy),wb=fx*(1-fy),wc=(1-fx)*fy,wd=fx*fy;
            if(upper){wc=fy;wd=0;d=b;}
            void Accumulate(int k,float w){
                var node=cells[k];
                node.left+=w*wl;node.right+=w*wr;node.back+=w*wt;node.total+=w;
            }
            Accumulate(a,wa);Accumulate(b,wb);Accumulate(c,wc);Accumulate(d,wd);
            samples.Add(new Point{p=q,a=a,b=b,c=c,d=d,wa=wa,wb=wb,wc=wc,wd=wd});
            // Store in descending weight order, even for UV / lining splits.
            void Swap(ref int j,ref int k,ref float x,ref float y){
                if(y>x){(j,k)=(k,j);(x,y)=(y,x);}
            }
            Swap(ref a,ref b,ref wa,ref wb);Swap(ref c,ref d,ref wc,ref wd);
            Swap(ref a,ref c,ref wa,ref wc);Swap(ref b,ref d,ref wb,ref wd);Swap(ref b,ref c,ref wb,ref wc);
            weights[i]=new BoneWeight{m_BoneIndex0=Index(a),m_BoneIndex1=Index(b),m_BoneIndex2=Index(c),
                m_BoneIndex3=Index(d),m_Weight0=wa,m_Weight1=wb,m_Weight2=wc,m_Weight3=wd};
        }
        points=samples.ToArray();
        foreach(var s in cells)if(s.total>0){s.left/=s.total;s.right/=s.total;s.back/=s.total;}
        Plugin.Note($"Agnes skirt: {Count} controls, {points.Length} linked vertices.");
    }

    // One floor tangent per character. In midair do not treat the root
    // as the ground. If no surface is loaded, use the actor's foot plane.
    static void Ground(Vector3 root,out Vector3 point,out Vector3 up)
    {
        point=root;up=Vector3.up;
        if(Physics.Raycast(root+Vector3.up*.22f,Vector3.down,out RaycastHit hit,1.25f,
            Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)
            && hit.normal.y>.63f && hit.point.y<=root.y+.10f){
            point=hit.point;up=hit.normal;
        }
    }

    public void Step(Transform actor,Transform hip,Quaternion bind,float left,float right,
        float liftL,float liftR,float trail,float dt)
    {
        var root=actor.position;
        var basis=hip.rotation*bind;
        var inv=Quaternion.Inverse(basis);
        var pelvis=hip.position;
        float unit=Math.Max(.01f,MathF.Abs(hip.lossyScale.y));
        Ground(root,out var ground,out var normal);
        var up=inv*normal;
        float height=Vector3.Dot(pelvis-ground,normal)/unit;
        var displacement=(root-last)/unit;
        float stride=left-right;
        bool reset=!ready || displacement.sqrMagnitude>2.25f;
        if(reset){
            air=side=fold=sprint=default;
            fastPoseReady=false;fastCaptureTime=0;
            foreach(var node in cells){node.tilt=default;node.retained=0;}
        }
        float stepSpeed=reset?0:Math.Min(1,MathF.Abs(stride-lastStride)/dt/640f);
        var speed=reset?Vector3.zero:Quaternion.Inverse(actor.rotation)*displacement/dt;
        last=root;lastStride=stride;ready=true;
        var vertical=inv*Vector3.up;
        float lean=vertical.y;
        float low=Smooth((.83f-(pelvis.y-root.y)/unit)/.43f);
        float inverted=Smooth((.86f-lean)/.82f);
        float knees=Smooth((Math.Max(left,right)-42)/32f);
        float goal=Math.Max(inverted,low*(.56f+.44f*knees));
        float tuck=Sat(fold.Follow(goal,goal>fold.value?35:14,dt));
        // Use planar speed so strafing and turning do not release the sprint hold.
        float planarSpeed=new Vector2(speed.x,speed.z).magnitude;
        float run=Math.Clamp(air.Follow(Math.Clamp(speed.z/5f,-.3f,1.18f)
            +.17f*stepSpeed,13,dt),-.3f,.55f)*(1-tuck);
        var relative=Quaternion.Inverse(actor.rotation)*basis;
        // Do not alter walking or slow running. Capture the already-open pose
        // only after entering high speed, averaging briefly across the gait.
        float runPose=1f-Smooth((inverted-.90f)/.10f);
        float sprintTarget=Smooth((planarSpeed-3.5f)/1.5f)*runPose;
        if(!fastPoseReady && sprintTarget>.5f){fastRelative=relative;fastCaptureTime=0;fastPoseReady=true;}
        float sprintLock=fastPoseReady?Sat(sprint.Follow(sprintTarget,14f,dt)):0f;
        SprintLock=sprintLock;
        if(fastPoseReady && sprintTarget>.5f && fastCaptureTime<.32f){
            float sample=1f-MathF.Exp(-dt*3.5f);
            fastRelative=Quaternion.Slerp(fastRelative,relative,sample);
            fastCaptureTime+=dt;
        }
        if(fastPoseReady && sprintTarget<.05f && sprint.value<.05f){fastPoseReady=false;fastCaptureTime=0;}
        // Keep the waist hinge attached to the live pelvis position. Stabilize
        // only the high-speed orientation and preserve low-speed behavior.
        float motionScale=.04f+.96f*(1f-sprintLock);
        float effectiveTuck=tuck*(1f-sprintLock);
        var livePitch=Mathf.DeltaAngle(0f,relative.eulerAngles.x);
        var heldYaw=Mathf.DeltaAngle(0f,fastRelative.eulerAngles.y);
        var heldRoll=Mathf.DeltaAngle(0f,fastRelative.eulerAngles.z);
        var leanAligned=Quaternion.Euler(livePitch,heldYaw,heldRoll);
        var rowTarget=actor.rotation*Quaternion.Slerp(relative,leanAligned,sprintLock);
        var worldPivot=pelvis;
        var rowLocalRotation=Quaternion.Inverse(hip.rotation)*rowTarget;
        var rowLocalPosition=hip.InverseTransformPoint(worldPivot);
        foreach(var row in rows){row.localRotation=rowLocalRotation;row.localPosition=rowLocalPosition;}
        float sway=side.Follow(Math.Clamp(-speed.x/5f+stride*.002f,-1f,1f),16,dt)
            *(1-effectiveTuck)*motionScale;
        float release=MathF.Exp(-dt*22);
        float landing=Smooth((.52f-height)/.3f)*Smooth((up.z-.32f)/.45f)*effectiveTuck;
        // A forward-leaning sprint can turn the last blue ruffle back up.
        // Fade out during a tuck, inversion or stop. Leave the rest of the train alone.
        float running=Smooth((air.value-.2f)/.5f)*Smooth((lean-.22f)/.25f)
            *Smooth(((pelvis.y-root.y)/unit-.55f)/.16f);
        float pitch=MathF.Atan2(-vertical.z,lean)*Mathf.Rad2Deg;
        // Narrow the wings more than the center. A little extra length
        // along the direction of the roll lets a bent heel clear the lining.
        for(int k=0;k<Rows;k++){
            depth[k]=1+.48f*effectiveTuck*(.32f+.68f*cells[k*Sectors].softness);
            rows[k].localScale=new Vector3(1,1,depth[k]);
        }
        for(int i=0;i<Count;i++){
            var s=cells[i];if(s.total==0)continue;
            float soft=s.softness;
            float rear=s.back;
            float front=s.left+s.right;
            float follow=(trail*rear-liftL*s.left-liftR*s.right)*motionScale;
            float lag=s.tilt.Follow(follow,44-24*soft,dt);
            // Give the heel and knee immediate clearance, then let the train settle.
            float angle=follow+(lag-follow)*(.18f+.28f*soft);
            angle*=1-.38f*effectiveTuck;
            angle+=run*motionScale*soft*(3.5f+5.5f*rear);
            float close=effectiveTuck*(.32f+.68f*soft);
            float spread=1f+.08f*s.lateral*sprintLock;
            s.scale=new Vector3(spread-(.11f+.35f*s.lateral)*close,1-.37f*close,1-(.40f+.12f*rear)*close);
            s.offset=new Vector3(.098f*sway*soft*soft+.108f*landing*front*s.side,.018f*soft*run*motionScale,
                -.043f*run*motionScale*soft*(1-front)+.04f*close*rear);
            s.angle=Quaternion.AngleAxis(angle,Vector3.right);
            if(i>Sectors/4 && i<3*Sectors/4 && running>0){
                // Bend around the next row, not the hip. The existing skin weights
                // blend this into the original pose over the last 20.5 cm.
                float back=-MathF.Cos(i*(2*MathF.PI/Sectors));
                // Keep the rear seam from fanning open as far in a sprint.
                // Blend the cap in above a normal run so slow motion is unchanged.
                float bendLimit=76f;
                float bend=running*motionScale*Smooth(back/.72f)*Math.Min(
                    Math.Clamp(pitch+angle-11f,0f,76f),bendLimit);
                // The rear seam sits 44 cm behind the pelvis at its centre.
                var seam=Vector3.Scale(new Vector3(0,seamY,-.44f*back),s.scale);
                var bent=Quaternion.AngleAxis(angle-bend,Vector3.right);
                s.offset+=s.angle*seam-bent*seam;
                s.angle=bent;
            }
            // Evaluate signed distances without baking or uploading a mesh each frame.
            var axis=new Vector3(up.x,up.y,up.z*depth[i/Sectors]);
            var n=Quaternion.Inverse(s.angle)*axis;
            s.plane=Vector3.Scale(n,s.scale);
            s.height=height+Vector3.Dot(axis,s.offset);
            s.push=0;
        }
        cells[Count].plane=up;cells[Count].height=height;cells[Count].push=0;
        for(int j=0;j<points.Length;j++)points[j].Contact(cells);
        for(int i=0;i<Count;i++){
            var s=cells[i];if(s.total==0)continue;
            s.retained=Math.Min(.85f,Math.Max(s.push,s.retained*release));
            // Let the cloth slide outwards on the contact plane. Simply
            // lifting a pinned trailing panel can pull it through a boot.
            var alongFloor=Vector3.right-up*up.x;
            var correction=(up+alongFloor*(landing*(.4f*s.side-.9f*up.x)))*s.retained;
            correction.z/=depth[i/Sectors];
            s.joint.localPosition=s.offset+correction;
            s.joint.localRotation=s.angle;
            s.joint.localScale=s.scale;
        }
    }
}

