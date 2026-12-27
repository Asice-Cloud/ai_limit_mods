using System;
using System.Collections.Generic;
using UnityEngine;

namespace ShizunaSkin;

// Pose-driven controls only. Every frame starts from bind space, so switching
// during an attack or a roll needs no warm-up or animation-state detection.
internal sealed class HelaMotion
{
    sealed class Panel
    {
        public Transform front, back, hem, drape, edge, yoke, knee, ankle, toe;
        public Vector3 pivot;
        public float sign, stride, heel, spread;
    }
    readonly Transform actor, hip, chest, hair, ties, bow;
    readonly Quaternion hipBind, chestBind;
    readonly Vector3 hairMount, tieMount, waist, bowMount;
    readonly Panel left, right;

    internal HelaMotion(Transform actor, Dictionary<string,Transform> bones,
        string[] names, Matrix4x4[] binds, Func<string,Transform,Vector3,Transform> attach)
    {
        this.actor=actor;
        hip=bones["Bip001 Pelvis"];
        chest=bones["Bip001 Spine2"];
        Matrix4x4 Bind(string name)=>binds[Array.IndexOf(names,name)];
        Vector3 Pivot(string name)=>Bind(name).inverse.MultiplyPoint3x4(Vector3.zero);
        var pelvis=Bind("Bip001 Pelvis");
        var head=Bind("Bip001 Head");
        hipBind=pelvis.rotation;
        chestBind=Bind("Bip001 Spine2").rotation;
        waist=pelvis.MultiplyPoint3x4(new Vector3(0,.95f,-.115f));
        var spine=Bind("Bip001 Spine1");
        bowMount=spine.MultiplyPoint3x4(Pivot("HelaBow"));
        bow=attach("HelaBow",bones["Bip001 Spine1"],bowMount);
        bow.localRotation=spine.rotation;
        hairMount=head.MultiplyPoint3x4(Pivot("HelaHair"));
        hair=attach("HelaHair",bones["Bip001 Head"],hairMount);
        hair.localRotation=head.rotation;
        tieMount=Pivot("HelaTies")-Pivot("HelaHair");
        ties=attach("HelaTies",hair,tieMount);
        Panel Side(string side,float sign)
        {
            var pivot=pelvis.MultiplyPoint3x4(Pivot("Front"+side));
            Transform Add(string label)
            {
                var joint=attach(label+side,hip,pivot);
                joint.localRotation=hipBind;
                return joint;
            }
            return new Panel {front=Add("Front"),back=Add("Back"),hem=Add("Hem"),drape=Add("Drape"),edge=Add("Edge"),yoke=Add("Yoke"),
                toe=bones["Bip001 "+side+" Toe0"],
                knee=bones["Bip001 "+side+" Calf"],ankle=bones["Bip001 "+side+" Foot"],
                pivot=pivot, sign=sign};
        }
        left=Side("L",-1);
        right=Side("R",1);
    }

    static float Angle(float z,float y)=>MathF.Atan2(z,-y)*57.29578f;
    void Measure(Panel p,Quaternion inv,float scale)
    {
        var root=hip.TransformPoint(p.pivot);
        var k=inv*(p.knee.position-root)/scale;
        var f=inv*(p.ankle.position-root)/scale;
        p.stride=Math.Clamp(Angle(k.z,k.y)+2.06f,-65,124);
        var toe=inv*(p.toe.position-root)/scale;
        p.heel=Math.Clamp(Math.Max(Angle(-f.z,Math.Min(-.08f,f.y))-7,
                                   Angle(-toe.z,Math.Min(-.08f,toe.y))-13),-19,55);
        p.spread=Math.Clamp((k.x*p.sign+.0066f)*145f,0,33);
    }

    // Move the long ends up from the actor's ground plane when the pelvis rolls.
    // Never use last frame's corrected position as the starting point.
    void Clear(Transform t,Vector3 a,Vector3 b,float scale)
    {
        float h=Math.Min(actor.InverseTransformPoint(t.TransformPoint(a)).y,
                         actor.InverseTransformPoint(t.TransformPoint(b)).y);
        if(h<.018f)t.position+=actor.up*((.018f-h)*scale);
    }
    void Dress(Panel p,Panel other,float scale,float height,Vector3 up)
    {
        float outwards=p.spread*p.sign;
        float forward=Math.Max(0,Math.Max(p.stride,other.stride*.91f)-1);
        float back=Math.Max(0,Math.Max(-p.stride,-other.stride*.63f)-4)
                    -Math.Clamp(Math.Min(p.stride,other.stride)*.66f,0,38);
        float heel=Math.Max(p.heel,other.heel*.84f);
        back=Math.Max(back,heel-8);
        float flex=Math.Min(forward/88f,1);
        float tuck=Math.Clamp((forward-86)/28,0,1);
        float spread=.028f*flex*p.sign;
        // Allow for the radius of the thigh as the skirt folds at the hip.
        p.front.localRotation=hipBind*Quaternion.Euler(-Math.Min(forward,110),0,outwards);
        // As the back approaches the ground, let the train lie behind
        // the pelvis. A vertical offset on its own bunches it inside the hips.
        float seated=Math.Clamp((.56f-height)/.34f,0,1)*Math.Clamp((up.y+.20f)*1.91f,0,1);
        float fan=Math.Clamp(up.x*2,-1,1)*seated;
        float sideways=fan*Math.Clamp((up.z-.49f)*3,0,1);
        back+=(52-back)*seated;
        p.back.localRotation=hipBind*Quaternion.Euler(back,0,outwards+fan*21+sideways*34);
        p.hem.localRotation=hipBind*Quaternion.Euler(Math.Max(back+seated*14,heel),0,outwards*.56f+fan*27+sideways*35);
        p.front.localPosition=p.pivot+hipBind*new Vector3(spread,.058f*flex*flex+.036f*tuck,.086f*flex-.092f*tuck);
        p.back.localPosition=p.hem.localPosition=p.pivot;
        Clear(p.front,new Vector3(0,-.51f,.14f),new Vector3(0,-.24f,.14f),scale);
        // Bend the long front panels gently over the knees instead of
        // letting the entire lower front extend in the direction of the thigh.
        var fold=new Vector3(0,-.310f,.112f);
        p.drape.localRotation=p.front.localRotation*Quaternion.Euler(flex*36,0,0);
        p.drape.localPosition=p.front.localPosition+p.front.localRotation*fold-p.drape.localRotation*fold;
        Clear(p.drape,new Vector3(0,-.51f,.14f),new Vector3(0,-.4f,.14f),scale);
        p.yoke.localRotation=p.edge.localRotation=p.back.localRotation;
        p.edge.localPosition=p.pivot;
        Clear(p.back,new Vector3(.067f*p.sign,-.16f,-.20f),new Vector3(-.05f*p.sign,-.161f,-.139f),scale);
        p.yoke.localPosition=Vector3.Lerp(p.pivot,p.back.localPosition,.235f);
        Clear(p.edge,new Vector3(.204f*p.sign,-.162f,-.111f),new Vector3(.187f*p.sign,-.218f,-.073f),scale);
        Clear(p.hem,new Vector3(.092f,-.65f,-.385f),new Vector3(0,-.42f,-.22f),scale);
    }
    internal void Step()
    {
        float scale=Math.Max(.01f,Math.Abs(actor.lossyScale.y));
        var inv=Quaternion.Inverse(hip.rotation*hipBind);
        Measure(left,inv,scale);
        Measure(right,inv,scale);
        float height=actor.InverseTransformPoint(hip.position).y;
        var up=inv*actor.up;
        Dress(left,right,scale,height,up);
        Dress(right,left,scale,height,up);

        // The short pair of ribbons under the hair starts at the back waist.
        bow.localPosition=bowMount;
        Clear(bow,new Vector3(-.075f,-.22f,-.31f),new Vector3(.075f,-.22f,-.31f),scale);
        // The hair ornament follows the skull while the lengths clear the waist.
        var spine=chest.rotation*chestBind;
        hair.localPosition=hairMount;
        var d=Quaternion.Inverse(spine)*(hip.TransformPoint(waist)-hair.position)/scale;
        float lift=Math.Clamp(Angle(-d.z,Math.Min(d.y,-.08f))-10,0,36);
        float lean=Math.Clamp(Vector3.Dot(spine*Vector3.forward,-actor.up),0,1);
        hair.rotation=spine*Quaternion.Euler(lift+lean*18,0,0);
        Clear(hair,new Vector3(-.305f,-.55f,-.21f),new Vector3(.305f,-.55f,-.21f),scale);
        Clear(hair,new Vector3(0,-.44f,-.32f),new Vector3(0,-.24f,-.17f),scale);
        float near=Math.Clamp((.65f-height)/.43f,0,1);
        ties.localRotation=Quaternion.Euler(-lean*29+near*14,0,0);
        ties.localPosition=tieMount;
        Clear(ties,new Vector3(-.426f,-.563f,-.483f),new Vector3(.423f,-.563f,-.483f),scale);
    }
}
