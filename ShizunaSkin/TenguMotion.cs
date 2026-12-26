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
        public Transform root,mid,tip,front,back,wing,knee;
        public float sign;
        public readonly List<Vector3> samples=new();
    }
    readonly Side left,right;
    readonly Transform actor,pelvis,chest,head;
    readonly Quaternion hipBind,chestBind,headBind;
    Vector3 previous,flow,lag;
    float runAmount;

    public TenguMotion(Transform actor,Dictionary<string,Transform> bones,string[] names,
                       Matrix4x4[] binds,Func<string,Transform,Vector3,Transform> attach)
    {
        this.actor=actor;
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
            return new Side {root=root,mid=mid,tip=tip,front=OnHip("Front"),back=OnHip("Back"),
                wing=OnHip("Wing"),knee=bones["Bip001 "+id+" Calf"],sign=sign};
        }
        left=Make("L",-1);right=Make("R",1);
        previous=head.position;
    }

    public void BindWings(Vector3[] p,BoneWeight[] weights,string[] names,Matrix4x4[] binds)
    {
        int l=Array.IndexOf(names,"WingL"),r=Array.IndexOf(names,"WingR");
        for(int i=0;i<p.Length;i++){
            int b=weights[i].m_BoneIndex0;
            if(b==l || b==r)(b==l?left:right).samples.Add(binds[b].MultiplyPoint3x4(p[i]));
        }
    }

    static float Smooth(float value)
    {
        float t=Math.Clamp(value,0f,1f);
        return t*t*(3-2*t);
    }

    // Move each floating ornament as a whole. Estimate the floor in actor
    // space from the exact support point of that side, even during a roll.
    static void ClearFloor(Side side,Vector3 up,float scale,float height)
    {
        var wing=side.wing;
        var axis=Quaternion.Inverse(wing.rotation)*up;
        float low=0;
        var samples=side.samples;
        for(int i=0;i<samples.Count;i++){
            var p=samples[i];
            low=Math.Min(low,p.x*axis.x+p.y*axis.y+p.z*axis.z);
        }
        float push=.014f-(height+low);
        if(push>0)wing.position+=up*(push*scale);
    }

    public void Step(float frameTime)
    {
        if(frameTime<=0)return;
        float dt=Math.Min(.0667f,frameTime);
        float scale=Math.Max(.01f,Math.Abs(actor.lossyScale.y));
        var pos=head.position;
        var speed=actor.InverseTransformDirection(pos-previous)/(scale*frameTime);
        previous=pos;
        if(speed.sqrMagnitude>280 || frameTime>.25f)speed=flow=lag=Vector3.zero;
        float runGoal=Smooth((Math.Max(0,speed.z)-6f)/2f);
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

            float lift=runAmount*(89f+2f*MathF.Sin(Time.time*8f));
            float sweep=runAmount*(35f+2f*MathF.Sin(Time.time*6f));
            // Sweep in actor space before lifting. Yawing after the lift pulls
            // the mirrored wing tips toward the center at large sweep angles.
            var pitch=Quaternion.AngleAxis(flow.x*.45f,Vector3.right);
            var sweepRotation=Quaternion.AngleAxis(s.sign*sweep,Vector3.up);
            var liftRotation=Quaternion.AngleAxis(s.sign*lift+flow.z*.25f,Vector3.forward);
            s.wing.rotation=wingBase*liftRotation*sweepRotation*pitch;
            ClearFloor(s,up,scale,height);
        }
        Pose(left,l,r);Pose(right,r,l);
    }
}
