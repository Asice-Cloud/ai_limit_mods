using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Object = UnityEngine.Object;

namespace ShizunaSkin;

// All meshes, materials and auxiliary joints belong to the new model only.
internal sealed class Skin
{
    internal GameObject Root;
    internal SkinnedMeshRenderer Visual;
    internal Transform Skeleton;
    internal Dictionary<string,Transform> bones = new();
    private readonly List<Object> assets = new();
    private readonly List<GameObject> helpers = new();
    private Vector3 lastPos, swing, velocity;
    private float nextBlink;
    private bool blink;
    private Transform hairA, hairB, hairC, ribbon;
    private Transform head, chest, pelvis;
    private Quaternion headBind, chestBind;
    private Vector3 waistGuide;
    private readonly string baseDir;
    public Skin(string dir) { baseDir=dir; }
    public void Dispose()
    {
        if(Root) { Root.SetActive(false); Object.Destroy(Root); }
        foreach(var h in helpers) if(h)Object.Destroy(h);
        foreach(var a in assets) if(a)Object.Destroy(a);
        assets.Clear(); helpers.Clear();
    }
    T Own<T>(T item) where T : Object {assets.Add(item);return item;}
    // Use the same deferred rendering and depth passes as Arrisa's opaque equipment.
    static Shader SelectShader()
    {
        Shader best=null;
        foreach(var s in Resources.FindObjectsOfTypeAll<Shader>())
            if(s && s.name=="HDRP/AiToon" && s.isSupported && (!best || s.passCount>best.passCount))best=s;
        if(!best)best=Shader.Find("HDRP/AiToon");
        if(!best || !best.isSupported)throw new Exception("Character shader unavailable");
        Plugin.Note($"Shader {best.name} passes={best.passCount}");
        return best;
    }
    Material MakeMaterial(string file,Shader shader)
    {
        if(Path.GetFileName(file)!=file || !file.EndsWith(".png"))throw new InvalidDataException(file);
        var tex=Own(new Texture2D(2,2,TextureFormat.RGBA32,true));
        if(!ImageConversion.LoadImage(tex,File.ReadAllBytes(Path.Combine(baseDir,file)),true))
            throw new InvalidDataException("Failed to read "+file);
        tex.name="Shizuna "+file;
        tex.wrapMode=TextureWrapMode.Repeat;
        var mat=Own(new Material(shader));mat.name="Shizuna "+file;
        bool iris=file=="5.png";
        mat.SetTexture("_BaseColorMap",tex);
        mat.SetColor("_MainColor",Color.white);
        void Param(string name,float val){if(mat.HasProperty(name))mat.SetFloat(name,val);}
        mat.renderQueue=2450;
        mat.SetOverrideTag("RenderType","Opaque");
        mat.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.EnableKeyword("N_F_O_ON");
        mat.EnableKeyword("N_F_RL_ON");
        Param("_Culling",0);
        Param("_CullModeForward",0);
        Param("_Opacity",1);
        Param("_TRANSMODE",0);
        Param("_EnableTextureTransparent",0);
        Param("_ZWrite",1);
        Param("_ZTestGBuffer",4);
        Param("_ZTestDepthEqualForOpaque",4);
        Param("_ZTeForLiOpa",3);
        Param("_BleModSour",1);Param("_BleModDest",0);
        Param("_SrcBlend",1);Param("_DstBlend",0);
        Param("_AlphaSrcBlend",1);Param("_AlphaDstBlend",0);
        Param("_SSRefGBu",10);Param("_GBuWriMas",14);Param("_SSRefDeOn",8);
        Param("_OutlineWidth",0);
        Param("_DirectionalLightIntensity",.8f);
        Param("_PointSpotlightIntensity",.7f);
        Param("_Smoothness",.18f);
        Param("_Metallic",0);
        Param("_RimLigInt",.25f);
        Param("_RimLightColorPower",.55f);
        Param("_SelfShadowThreshold",.5f);
        mat.SetColor("_SelfShadowRealTimeShadowColor", new Color(.30f,.30f,.30f,1));
        Param("_AlphaBasedCutout",iris?1:0);
        if(iris){mat.EnableKeyword("N_F_TRANS_ON");Param("_Cutout",.4f);}
        mat.SetShaderPassEnabled("MotionVectors",false);
        if(mat.FindPass("GBuffer")<0 || mat.FindPass("DepthOnly")<0)
            throw new InvalidDataException("Missing character depth or normal pass");
        return mat;
    }
    Transform Attach(string key,Transform parent,Vector3 pivot)
    {
        var obj=new GameObject("Shizuna."+key);
        helpers.Add(obj);
        var tr=obj.transform;
        tr.SetParent(parent,false);
        tr.localPosition=pivot;
        bones.Add(key,tr);
        return tr;
    }
    // Anchor each spring chain in rest space, even during an attack, never in the current pose.
    public void Build(Transform actor)
    {
        Skeleton=actor.Find("Bip001");
        if(!Skeleton)throw new InvalidDataException("No direct Bip001 child on "+actor.name);
        foreach(var t in Skeleton.GetComponentsInChildren<Transform>(true))
            if(t.name.StartsWith("Bip001 "))bones.TryAdd(t.name,t);
        Root=new GameObject("ShizunaSkin.Local");
        Root.SetActive(false);Root.transform.SetParent(actor,false);
        Visual=Root.AddComponent<SkinnedMeshRenderer>();
        using var r=new BinaryReader(new MemoryStream(File.ReadAllBytes(Path.Combine(baseDir,"Shizuna.mesh"))));
        if(r.ReadUInt32()!=0x315A4853)throw new InvalidDataException("SHZ1");
        int Count(int cap){int n=r.ReadInt32();return n>0&&n<=cap?n:throw new InvalidDataException("size");}
        Vector3 Vec()=>new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
        int nb=Count(128);var labels=new string[nb];var binds=new Matrix4x4[nb];
        var joints=new Transform[nb];
        for(int i=0;i<nb;i++)
        {
            labels[i]=r.ReadString();var m=new Matrix4x4();
            for(int y=0;y<4;y++)for(int x=0;x<4;x++)m[y,x]=r.ReadSingle();
            binds[i]=m;
        }
        Matrix4x4 HeadBind=binds[Array.IndexOf(labels,"Bip001 Head")];
        head=bones["Bip001 Head"]; chest=bones["Bip001 Spine2"]; pelvis=bones["Bip001 Pelvis"];
        headBind=HeadBind.rotation;
        chestBind=binds[Array.IndexOf(labels,"Bip001 Spine2")].rotation;
        // A point just behind the coat at the waist, expressed in pelvis space.
        waistGuide=binds[Array.IndexOf(labels,"Bip001 Pelvis")].MultiplyPoint3x4(new Vector3(0,.93f,-.15f));
        Transform top(string name,Vector3 anchor)
        {
            var t=Attach(name,bones["Bip001 Head"],HeadBind.MultiplyPoint3x4(anchor));
            t.localRotation=HeadBind.rotation;
            return t;
        }
        hairA=top("HairA",new Vector3(0,1.378f,-.087f));
        hairB=Attach("HairB",hairA,new Vector3(0,-.196f,-.047f));
        hairC=Attach("HairC",hairB,new Vector3(0,-.162f,-.025f));
        ribbon=top("Ribbon",new Vector3(-.077f,1.407f,-.099f));
        for(int i=0;i<nb;i++)
            if(!bones.TryGetValue(labels[i],out joints[i]))throw new InvalidDataException("Bone missing: "+labels[i]);
        int n=Count(64000);
        var p=new Vector3[n];var normal=new Vector3[n];var uv=new Vector2[n];var delta=new Vector3[n];
        var w=new BoneWeight[n];
        for(int i=0;i<n;i++)
        {
            p[i]=Vec();normal[i]=Vec();uv[i]=new Vector2(r.ReadSingle(),r.ReadSingle());delta[i]=Vec();
            w[i]=new BoneWeight{m_BoneIndex0=r.ReadByte(),m_BoneIndex1=r.ReadByte(),m_BoneIndex2=r.ReadByte(),m_BoneIndex3=r.ReadByte(),m_Weight0=r.ReadSingle(),m_Weight1=r.ReadSingle(),m_Weight2=r.ReadSingle(),m_Weight3=r.ReadSingle()};
        }
        var mesh=Own(new Mesh());mesh.name="Shizuna.Body";
        mesh.vertices=p;mesh.normals=normal;mesh.uv=uv;
        mesh.bindposes=binds;mesh.boneWeights=w;
        var shader=SelectShader();
        int nm=Count(16);mesh.subMeshCount=nm;
        var materials=new Material[nm];
        for(int i=0;i<nm;i++)
        {
            string name=r.ReadString();
            var indices=new int[Count(500000)];
            for(int k=0;k<indices.Length;k++)indices[k]=r.ReadUInt16();
            mesh.SetTriangles((Il2CppStructArray<int>)indices,i);
            materials[i]=MakeMaterial(name,shader);
        }
        if(r.BaseStream.Position!=r.BaseStream.Length)throw new InvalidDataException("Trailing bytes");
        mesh.RecalculateBounds();
        mesh.RecalculateTangents();
        try {mesh.AddBlendShapeFrame("Blink",100,delta,null,null);blink=true;}
        catch(Exception e){Plugin.Note("Blink unavailable: "+e.Message);}
        Visual.rootBone=bones["Bip001 Pelvis"];Visual.bones=joints;Visual.sharedMesh=mesh;
        Visual.sharedMaterials=materials;Visual.quality=SkinQuality.Bone4;
        Visual.updateWhenOffscreen=true;
        Visual.localBounds=new Bounds(Vector3.zero,Vector3.one*4.5f);
        lastPos=hairA.position;nextBlink=Time.time+3.1f;
        Plugin.Note($"Fitted {n} vertices, {nb} joints, {nm} materials. Blink={blink}.");
    }
    public void Animate()
    {
        // Keep the root on the head, but stop a raised chin from driving the long
        // strands into the jacket. Work in chest space so the limit rolls with Arrisa.
        var back=chest.rotation*chestBind;
        var waist=Quaternion.Inverse(back)*(pelvis.TransformPoint(waistGuide)-hairA.position);
        // The inner strands already slope back by about eight degrees at rest.
        var lift=Math.Clamp(MathF.Atan2(-waist.z,Math.Max(.1f,-waist.y))*57.29578f-7f,0f,25f);
        hairA.rotation=Quaternion.RotateTowards(back,head.rotation*headBind,2f)*Quaternion.Euler(lift,0,0);
        var dt=Math.Min(.033f,Time.deltaTime);
        if(dt<=0)return;
        var pos=hairA.position;
        var move=Root.transform.InverseTransformDirection((pos-lastPos)/dt);lastPos=pos;
        if(move.sqrMagnitude>280)move=Vector3.zero;
        var goal=new Vector3(Math.Clamp(move.z*2.3f+move.y*.42f,-4,13),0,Math.Clamp(-move.x*2,-10,10));
        velocity+=((goal-swing)*95f-velocity*14f)*dt;swing+=velocity*dt;
        var tips=new Vector3(Math.Max(-.5f,swing.x),0,swing.z);
        hairB.localRotation=Quaternion.Euler(tips);hairC.localRotation=Quaternion.Euler(tips*.65f);
        ribbon.localRotation=headBind*Quaternion.Euler(swing*1.25f);
        if(blink && Time.time>nextBlink)
        {
            var f=(Time.time-nextBlink)/.16f;
            Visual.SetBlendShapeWeight(0,Math.Max(0,1-Math.Abs(f*2-1))*100);
            if(f>=1)nextBlink=Time.time+3.2f+.85f*MathF.Sin(Time.time);
        }
    }
}
