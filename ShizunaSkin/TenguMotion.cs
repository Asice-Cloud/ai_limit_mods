using System;
using System.Collections.Generic;
using UnityEngine;

namespace ShizunaSkin;

// Each tail has its own root and two flexible sections. The two floating
// ornaments are separate rigid pieces, independent of the short cloth skirt.
internal sealed class TenguMotion
{
    sealed class Side
    {
        public Transform root,mid,tip,front,back,wing,knee,glow;
        public Transform[] feathers;
        public float sign;
        public Vector3 wingBindPosition;
        public readonly List<WingSample> samples=new();
    }
    sealed class WingSample
    {
        public Transform bone;
        public Vector3 point;
    }
    readonly Side left,right;
    readonly Dictionary<string,Transform> bones;
    readonly Transform actor,pelvis,chest,head;
    readonly Quaternion hipBind,chestBind,headBind;
    Vector3 previousRoot,flow,lag;
    float runAmount;
    bool loggedOpen;
    Renderer glowLeft,glowRight;
    Renderer haloLeft,haloRight;
    MaterialPropertyBlock glowLeftBlock,glowRightBlock;
    MaterialPropertyBlock haloLeftBlock,haloRightBlock;
    bool glowVisible=true;

    public TenguMotion(Transform actor,Dictionary<string,Transform> bones,string[] names,
                       Matrix4x4[] binds,Func<string,Transform,Vector3,Transform> attach)
    {
        this.actor=actor;
        this.bones=bones;
        pelvis=bones["Bip001 Pelvis"];chest=bones["Bip001 Spine2"];head=bones["Bip001 Head"];
        Matrix4x4 Bind(string name) => binds[Array.IndexOf(names,name)];
        Vector3 Pivot(string name) => Bind(name).inverse.MultiplyPoint3x4(Vector3.zero);
        var hip=Bind("Bip001 Pelvis");var skull=Bind("Bip001 Head");
        hipBind=hip.rotation;headBind=skull.rotation;chestBind=Bind("Bip001 Spine2").rotation;
        Side Make(string id,float sign)
        {
            var tail="Tail"+id;
            var a=Pivot(tail+"A");var b=Pivot(tail+"B");
            var root=attach(tail+"A",head,skull.MultiplyPoint3x4(a));
            root.localRotation=headBind;
            var mid=attach(tail+"B",root,b-a);
            var tip=attach(tail+"C",mid,Pivot(tail+"C")-b);
            Transform OnHip(string part)
            {
                var joint=attach(part+id,pelvis,hip.MultiplyPoint3x4(Pivot(part+id)));
                joint.localRotation=hipBind;
                return joint;
            }
            var wing=OnHip("Wing");
            var glow=attach("WingGlow"+id,wing,new Vector3(0,0,-.055f));
            glow.localRotation=Quaternion.identity;
            var feathers=new Transform[5];
            var wingPivot=Pivot("Wing"+id);
            for(int i=0;i<feathers.Length;i++){
                var name="Wing"+id+"_"+(i+1).ToString("00");
                feathers[i]=attach(name,wing,Pivot(name)-wingPivot);
                feathers[i].localRotation=Quaternion.identity;
            }
            return new Side {root=root,mid=mid,tip=tip,front=OnHip("Front"),back=OnHip("Back"),
                wing=wing,glow=glow,feathers=feathers,wingBindPosition=wing.localPosition,
                knee=bones["Bip001 "+id+" Calf"],sign=sign};
        }
        left=Make("L",-1);right=Make("R",1);
        previousRoot=actor.position;
    }

    internal Transform GlowLeft => left.glow;
    internal Transform GlowRight => right.glow;

    internal void BindGlow(Renderer l,Renderer r,Renderer haloL,Renderer haloR)
    {
        glowLeft=l;glowRight=r;
        haloLeft=haloL;haloRight=haloR;
        glowLeftBlock=new MaterialPropertyBlock();
        glowRightBlock=new MaterialPropertyBlock();
        haloLeftBlock=new MaterialPropertyBlock();
        haloRightBlock=new MaterialPropertyBlock();
        SetGlow(0);
    }

    internal void ShowGlow(bool visible)
    {
        glowVisible=visible;
        SetGlow(runAmount);
    }

    void SetGlow(float amount)
    {
        float pulse=.26f+.04f*MathF.Sin(Time.time*7f);
        var tint=new Color(.06f,.34f,1.15f,pulse*Math.Clamp(amount,0f,1f));
        if(glowLeft){
            glowLeft.enabled=glowVisible && amount>.005f;
            glowLeftBlock.SetColor("_UnlitColor",tint);
            glowLeft.SetPropertyBlock(glowLeftBlock);
        }
        if(glowRight){
            glowRight.enabled=glowVisible && amount>.005f;
            glowRightBlock.SetColor("_UnlitColor",tint);
            glowRight.SetPropertyBlock(glowRightBlock);
        }
        var haloTint=new Color(.08f,.42f,1.5f,(.12f+.025f*MathF.Sin(Time.time*6f))*Math.Clamp(amount,0f,1f));
        if(haloLeft){
            haloLeft.enabled=glowVisible && amount>.005f;
            haloLeftBlock.SetColor("_UnlitColor",haloTint);
            haloLeft.SetPropertyBlock(haloLeftBlock);
        }
        if(haloRight){
            haloRight.enabled=glowVisible && amount>.005f;
            haloRightBlock.SetColor("_UnlitColor",haloTint);
            haloRight.SetPropertyBlock(haloRightBlock);
        }
    }

    public void BindWings(Vector3[] p,BoneWeight[] weights,string[] names,Matrix4x4[] binds)
    {
        void Add(Side side,int b,float influence,int vertex){
            if(influence<=.001f || b<0 || b>=names.Length)return;
            var name=names[b];
            var prefix="Wing"+(side.sign<0?"L":"R");
            if(name!=prefix && !name.StartsWith(prefix+"_"))return;
            side.samples.Add(new WingSample{bone=bones[name],point=binds[b].MultiplyPoint3x4(p[vertex])});
        }
        for(int i=0;i<p.Length;i++){
            var w=weights[i];
            Add(left,w.m_BoneIndex0,w.m_Weight0,i);Add(left,w.m_BoneIndex1,w.m_Weight1,i);
            Add(left,w.m_BoneIndex2,w.m_Weight2,i);Add(left,w.m_BoneIndex3,w.m_Weight3,i);
            Add(right,w.m_BoneIndex0,w.m_Weight0,i);Add(right,w.m_BoneIndex1,w.m_Weight1,i);
            Add(right,w.m_BoneIndex2,w.m_Weight2,i);Add(right,w.m_BoneIndex3,w.m_Weight3,i);
        }
    }

    static float Smooth(float value)
    {
        float t=Math.Clamp(value,0f,1f);
        return t*t*(3-2*t);
    }

    // Original PMX feather sections, ordered 01 through 05 on each wing.
    // Positive and negative angles spread the upper and lower tips apart.
    static readonly float[] FeatherFan={25f,35f,-30f,-18f,4f};
    static readonly float[] FeatherSweep={0f,4f,-4f,-2f,0f};

    // Move the wing root as a whole. Estimate the floor from its posed,
    // individually weighted feather supports, even during a roll.
    static void ClearFloor(Side side,Transform actor,Vector3 up,float scale)
    {
        var wing=side.wing;
        // Start at the original bind pivot every frame. Floor clearance is an
        // absolute correction, never an increment on top of last frame's pose.
        wing.localPosition=side.wingBindPosition;
        var anchor=wing.position;
        float low=0;
        var samples=side.samples;
        for(int i=0;i<samples.Count;i++){
            var p=samples[i].bone.TransformPoint(samples[i].point)-anchor;
            low=Math.Min(low,Vector3.Dot(p,up)/scale);
        }
        float height=Vector3.Dot(anchor-actor.position,up)/scale;
        float push=Math.Max(0,.014f-(height+low));
        wing.position=anchor+up*(push*scale);
    }

    public void Step(float frameTime)
    {
        if(frameTime<=0)return;
        float dt=Math.Min(.0667f,frameTime);
        float scale=Math.Max(.01f,Math.Abs(actor.lossyScale.y));
        var root=actor.position;
        var speed=actor.InverseTransformDirection(root-previousRoot)/(scale*frameTime);
        previousRoot=root;
        if(speed.sqrMagnitude>280 || frameTime>.25f){
            speed=flow=lag=Vector3.zero;
            runAmount=0;
        }
        float planarSpeed=new Vector2(speed.x,speed.z).magnitude;
        float runGoal=Smooth((planarSpeed-3.5f)/1.5f);
        var goal=new Vector3(Math.Clamp(speed.z*.95f+speed.y*.4f,-3,8),0,Math.Clamp(-speed.x*1.6f,-6,6));
        flow+=(goal-flow)*(1-MathF.Exp(-13*dt));
        lag+=(flow-lag)*(1-MathF.Exp(-9*dt));

        var hip=pelvis.rotation*hipBind;
        var inv=Quaternion.Inverse(hip);
        var spine=chest.rotation*chestBind;
        var skull=head.rotation*headBind;
        var up=actor.up;
        float height=Vector3.Dot(pelvis.position-actor.position,up)/scale;
        float upright=Smooth((height-.43f)/.30f)*Smooth((Vector3.Dot(up,hip*Vector3.up)+.08f)/.6f);
        runGoal*=upright;
        runAmount+=(runGoal-runAmount)*(1-MathF.Exp(-8f*dt));
        SetGlow(runAmount);
        bool open=runAmount>=.5f;
        if(open!=loggedOpen){
            Plugin.Note($"Tengu wings {(open?"open":"closed")} at {planarSpeed:0.0} m/s planar speed (local z {speed.z:0.0}).");
            loggedOpen=open;
        }
        // Keep the characteristic rearward arc, reducing the angle at the
        // ends when leaning forward. Let the whole chain turn over in a roll.
        float lean=Smooth((Vector3.Dot(up,spine*Vector3.back)-.12f)/.68f)*upright;
        var tailBase=Quaternion.Slerp(spine,skull,.26f);
        var wingBase=Quaternion.Slerp(hip,actor.rotation,.30f*runAmount);
        float Stride(Side s){
            var v=inv*(s.knee.position-s.front.position)/scale;
            return Math.Clamp(MathF.Atan2(v.z,Math.Max(.025f,-v.y))*57.29578f+2.06f,-65f,88f);
        }
        float l=Stride(left),r=Stride(right);
        void Pose(Side s,float stride,float other)
        {
            s.root.rotation=tailBase*Quaternion.Euler(0,0,flow.z*.23f);
            s.mid.localRotation=Quaternion.Euler(flow.x*.55f-lean*12f,0,flow.z*.6f);
            s.tip.localRotation=Quaternion.Euler(lag.x*.42f-lean*17f,0,lag.z*.55f);

            float raise=Math.Max(0,Math.Max(stride,other*.45f)-3);
            float trail=Math.Max(0,-Math.Min(stride,other*.35f)-4);
            var knee=inv*(s.knee.position-s.front.position)/scale;
            float spread=s.sign*Math.Clamp((knee.x*s.sign-.0067f)*83f,0f,21f);
            s.front.localRotation=hipBind*Quaternion.Euler(-raise*.86f,0,spread);
            s.back.localRotation=hipBind*Quaternion.Euler(trail*.74f,0,spread);

            float wingSpread=runAmount*(55f+2f*MathF.Sin(Time.time*8f));
            float sweep=runAmount*(18f+2f*MathF.Sin(Time.time*6f));
            var pitch=Quaternion.AngleAxis(flow.x*.45f,Vector3.right);
            var sweepRotation=Quaternion.AngleAxis(s.sign*sweep,Vector3.up);
            var pitchUpRotation=Quaternion.AngleAxis(45f*runAmount,Vector3.right);
            var liftRotation=Quaternion.AngleAxis(s.sign*wingSpread+flow.z*.25f,Vector3.forward);
            // Lift each mirror-image wing outward around its own side, pitch
            // the rearward fan upward, then add a restrained rear sweep.
            s.wing.rotation=wingBase*sweepRotation*pitchUpRotation*liftRotation*pitch;
            for(int i=0;i<s.feathers.Length;i++){
                float fan=FeatherFan[i]*runAmount*s.sign;
                float rake=FeatherSweep[i]*runAmount*s.sign;
                s.feathers[i].localRotation=Quaternion.AngleAxis(fan,Vector3.forward)*
                    Quaternion.AngleAxis(rake,Vector3.up);
            }
            ClearFloor(s,actor,up,scale);
        }
        Pose(left,l,r);Pose(right,r,l);
    }
}
