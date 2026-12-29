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
    private Transform[] tipJoints;
    private float runAmount, dropLeft, dropRight;
    private Transform frontL, frontR, train, kneeL, kneeR, footL, footR;
    private Texture2D cloth;
    private Quaternion pelvisBind;
    private SkirtMotion skirt;
    private TenguMotion tengu;
    private HelaMotion hela;
    private HairMotion flow;
    private readonly string baseDir;
    internal SkinId Id {get;}
    private bool IsAgnes=>Id==SkinId.Agnes;
    private bool IsTengu=>Id==SkinId.Tengu;
    private bool IsHela=>Id==SkinId.Hela;
    private string Name=>Id.ToString();
    public Skin(string dir,SkinId id) { baseDir=dir;Id=id; }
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
        bool halo=IsAgnes && file=="Halo.png";
        bool iris=file=="5.png"||file=="chr5001_c49_eyes_a.png"||((IsTengu||IsHela) && file=="Iris.png")
                  ||(IsHela && file=="IrisLight.png");
        bool portrait=iris||file=="chr5001_00.png"||file=="4.png"||((IsTengu||IsHela) && file=="Face.png");
        var tex=cloth;
        if(!halo){
            tex=Own(new Texture2D(2,2,TextureFormat.RGBA32,true));
            if(!ImageConversion.LoadImage(tex,File.ReadAllBytes(Path.Combine(baseDir,file)),true))
                throw new InvalidDataException("Failed to read "+file);
            tex.name=Name+" "+file;
            tex.wrapMode=TextureWrapMode.Repeat;
            if(portrait)tex.mipMapBias=-.5f;
            if(file=="chr5001_c49_03.png")cloth=tex;
        }else if(!tex)throw new InvalidDataException("Missing shared halo texture");
        // Keep just the irises out of the scene reflection pass. They sit behind
        // the lids, retain depth testing and still disappear when blinking.
        if(iris){
            Shader eye=null;
            foreach(var s in Resources.FindObjectsOfTypeAll<Shader>())
                if(s && s.name=="HDRP/Unlit" && s.isSupported && (!eye||s.passCount>eye.passCount))eye=s;
            if(eye){
                var m=Own(new Material(eye));
                if(m.FindPass("DepthForwardOnly")>=0 && m.FindPass("ForwardOnly")>=0){
                    m.name=Name+(file=="IrisLight.png"?" Iris highlight":" Iris");
                    m.SetTexture("_UnlitColorMap",tex);
                    m.SetColor("_UnlitColor",Id switch {
                        SkinId.Agnes => new Color(.67f,.79f,.80f,1),
                        SkinId.Tengu => new Color(.80f,.80f,.80f,1),
                        SkinId.Hela => new Color(.83f,.83f,.83f,1),
                        _ => new Color(.64f,.77f,.84f,1)
                    });
                    m.SetFloat("_CullMode",0);
                    if(m.HasProperty("_CullModeForward"))m.SetFloat("_CullModeForward",0);
                    if(m.HasProperty("_ZWrite"))m.SetFloat("_ZWrite",1);
                    m.SetFloat("_AlphaCutoffEnable",1);m.SetFloat("_AlphaCutoff",.4f);
                    m.EnableKeyword("_ALPHATEST_ON");
                    m.renderQueue=2450;
                    if(IsAgnes || IsTengu || IsHela)
                    {
                        // Draw after opaque scene lighting and reflections, before
                        // ordinary particles. Keep the original opaque cutout and
                        // test against the face, lashes, hair and world depth.
                        m.renderQueue=file=="IrisLight.png"?2951:2950;
                        m.SetFloat("_ZTestDepthEqualForOpaque",4); // LessEqual
                        m.SetFloat("_ZTestTransparent",4);
                        m.SetFloat("_SrcBlend",1);
                        m.SetFloat("_DstBlend",0);
                        m.SetFloat("_StencilWriteMask",0);
                        m.SetShaderPassEnabled("MotionVectors",false);
                        m.SetShaderPassEnabled("ShadowCaster",false);
                    }
                    return m;
                }
            }
        }
        var mat=Own(new Material(shader));mat.name=Name+" "+file;
        mat.SetTexture("_BaseColorMap",tex);
        mat.SetColor("_MainColor",halo?new Color(1.85f,1.55f,1.1f,1):Color.white);
        void Param(string name,float val){if(mat.HasProperty(name))mat.SetFloat(name,val);}
        mat.renderQueue=2450;
        mat.SetOverrideTag("RenderType","Opaque");
        mat.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
        if(IsAgnes||IsTengu||IsHela||portrait||file=="1.png"){
            // The narrow halo and the separate lining already define their own edges.
            mat.SetShaderPassEnabled("SRPDefaultUnlit",false);
        }else mat.EnableKeyword("N_F_O_ON");
        if(!portrait)mat.EnableKeyword("N_F_RL_ON");
        // Agnes's lining has separate coincident triangles facing the other way.
        int cull=file=="chr5001_c49_03.png"?2:0;
        Param("_Culling",cull);
        Param("_CullModeForward",cull);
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
        Param("_RimLigInt",portrait?0:.25f);
        if(portrait){
            Param("_Saturation",iris?1.22f:1.03f);
            Param("_GlossIntensity",0);
        }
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
        var obj=new GameObject(Name+"."+key);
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
        using var r=new BinaryReader(new MemoryStream(File.ReadAllBytes(Path.Combine(baseDir,Name+".mesh"))));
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
        Vector3 Pivot(string key)=>binds[Array.IndexOf(labels,key)].inverse.MultiplyPoint3x4(Vector3.zero);
        if(IsHela){
            hela=new HelaMotion(actor,bones,labels,binds,Attach);
        }else if(IsTengu){
            tengu=new TenguMotion(actor,bones,labels,binds,Attach);
        }else{
            var a=Pivot("HairA");var b=Pivot("HairB");
            hairA=top("HairA",a);
            hairB=Attach("HairB",hairA,b-a);
            hairC=Attach("HairC",hairB,Pivot("HairC")-b);
            lastPos=hairA.position;
            if(!IsAgnes)ribbon=top("Ribbon",Pivot("Ribbon"));
        }
        if(IsAgnes){
            var hip=binds[Array.IndexOf(labels,"Bip001 Pelvis")];
            pelvisBind=hip.rotation;
            Transform panel(string key){
                var t=Attach(key,pelvis,hip.MultiplyPoint3x4(Pivot(key)));
                t.localRotation=pelvisBind;
                return t;
            }
            frontL=panel("FrontL");frontR=panel("FrontR");train=panel("Train");
            kneeL=bones["Bip001 L Calf"];kneeR=bones["Bip001 R Calf"];
            footL=bones["Bip001 L Foot"];footR=bones["Bip001 R Foot"];
        }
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
        if(IsAgnes){
            skirt=new SkirtMotion();
            skirt.Bind(p,w,labels,ref joints,ref binds,pelvis,Attach);
            BindEnds(p,w,labels,Pivot("HairA"),ref joints,ref binds);
        }
        if(IsAgnes||IsHela)flow=new HairMotion(actor,p,w,labels,ref joints,ref binds,Attach,IsHela);
        tengu?.BindWings(p,w,labels,binds);
        var mesh=Own(new Mesh());mesh.name=Name+".Body";
        mesh.vertices=p;mesh.normals=normal;mesh.uv=uv;
        mesh.bindposes=binds;mesh.boneWeights=w;
        var shader=SelectShader();
        int nm=Count(16);mesh.subMeshCount=nm;
        var materials=new Material[nm];
        int[] wingTriangles=null;
        for(int i=0;i<nm;i++)
        {
            string name=r.ReadString();
            var indices=new int[Count(500000)];
            for(int k=0;k<indices.Length;k++)indices[k]=r.ReadUInt16();
            mesh.SetTriangles((Il2CppStructArray<int>)indices,i);
            if(IsTengu && name=="Wings.png")wingTriangles=indices;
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
        // The custom blue wing halo and added light-wing geometry were
        // intentionally withdrawn. Keep the original Tengu wing materials
        // and the existing high-speed physical wing motion only.
        nextBlink=Time.time+3.1f;
        Plugin.Note($"Fitted {n} vertices, {joints.Length} joints, {nm} materials. Blink={blink}.");
    }
    private void BuildWingGlow(Vector3[] p,Vector3[] normal,Vector2[] uv,BoneWeight[] weights,
                               string[] labels,Matrix4x4[] binds,Transform[] joints,int[] triangles)
    {
        Shader shader=null;
        foreach(var s in Resources.FindObjectsOfTypeAll<Shader>())
            if(s && s.name=="HDRP/Unlit" && s.isSupported && (!shader||s.passCount>shader.passCount))shader=s;
        if(!shader)shader=Shader.Find("HDRP/Unlit");
        if(!shader || !shader.isSupported){Plugin.Note("Tengu blue wing glow unavailable: HDRP/Unlit not found.");return;}
        float SideWeight(BoneWeight w,bool left){
            float sum=0;
            void Add(int b,float x){
                if(x<=0 || b<0 || b>=labels.Length)return;
                string n=labels[b],prefix=left?"WingL":"WingR";
                if(n==prefix || n.StartsWith(prefix+"_"))sum+=x;
            }
            Add(w.m_BoneIndex0,w.m_Weight0);Add(w.m_BoneIndex1,w.m_Weight1);
            Add(w.m_BoneIndex2,w.m_Weight2);Add(w.m_BoneIndex3,w.m_Weight3);
            return sum;
        }
        var leftIndices=new List<int>();var rightIndices=new List<int>();
        for(int i=0;i+2<triangles.Length;i+=3){
            int a=triangles[i],b=triangles[i+1],c=triangles[i+2];
            float l=(SideWeight(weights[a],true)+SideWeight(weights[b],true)+SideWeight(weights[c],true))/3f;
            float r=(SideWeight(weights[a],false)+SideWeight(weights[b],false)+SideWeight(weights[c],false))/3f;
            if(Math.Max(l,r)<.6f)continue;
            var dest=l>r?leftIndices:rightIndices;
            dest.Add(a);dest.Add(b);dest.Add(c);
        }
        if(leftIndices.Count==0 || rightIndices.Count==0){
            Plugin.Note("Tengu blue wing glow unavailable: wing triangles not found.");return;
        }
        var glowVertices=new Vector3[p.Length];
        for(int i=0;i<p.Length;i++)glowVertices[i]=p[i]+normal[i]*.0025f;
        Material mat=Own(new Material(shader));
        mat.name="Tengu blue wing glow";
        mat.SetTexture("_UnlitColorMap",Texture2D.whiteTexture);
        mat.SetColor("_UnlitColor",new Color(.06f,.34f,1.15f,0));
        mat.SetFloat("_SurfaceType",1);
        mat.SetFloat("_BlendMode",0);
        mat.SetFloat("_ZWrite",0);
        mat.SetFloat("_ZTestTransparent",4);
        mat.SetFloat("_SrcBlend",5);
        mat.SetFloat("_DstBlend",10);
        mat.SetFloat("_AlphaSrcBlend",1);
        mat.SetFloat("_AlphaDstBlend",10);
        mat.SetFloat("_CullMode",0);
        if(mat.HasProperty("_CullModeForward"))mat.SetFloat("_CullModeForward",0);
        mat.SetOverrideTag("RenderType","Transparent");
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.DisableKeyword("_ALPHATEST_ON");
        mat.renderQueue=3000;
        mat.SetShaderPassEnabled("DepthOnly",false);
        mat.SetShaderPassEnabled("DepthForwardOnly",false);
        mat.SetShaderPassEnabled("MotionVectors",false);
        Mesh MakeGlowMesh(string side,List<int> indices,Vector3[] vertices){
            var result=Own(new Mesh());result.name="Tengu."+side+".Glow";
            result.vertices=vertices;result.normals=normal;result.uv=uv;
            result.bindposes=binds;result.boneWeights=weights;result.subMeshCount=1;
            result.SetTriangles((Il2CppStructArray<int>)indices.ToArray(),0);
            result.RecalculateBounds();
            return result;
        }
        Renderer MakeRenderer(string side,List<int> indices,Vector3[] vertices){
            var go=new GameObject("Tengu.WingGlow."+side);helpers.Add(go);
            go.transform.SetParent(Root.transform,false);
            var renderer=go.AddComponent<SkinnedMeshRenderer>();
            var skinned=(SkinnedMeshRenderer)renderer;
            skinned.rootBone=bones["Bip001 Pelvis"];
            skinned.bones=joints;skinned.sharedMesh=MakeGlowMesh(side,indices,vertices);
            skinned.sharedMaterial=mat;skinned.quality=SkinQuality.Bone4;
            skinned.updateWhenOffscreen=true;
            skinned.localBounds=new Bounds(Vector3.zero,Vector3.one*4.5f);
            return renderer;
        }
        var leftRenderer=MakeRenderer("L",leftIndices,glowVertices);
        var rightRenderer=MakeRenderer("R",rightIndices,glowVertices);
        Mesh MakeFlameMesh(bool left){
            float sign=left?-1f:1f;
            var vertices=new List<Vector3>();var uv2=new List<Vector2>();var faces=new List<int>();
            void AddRibbon(Vector3[] centers,float[] widths){
                int first=vertices.Count;
                for(int i=0;i<centers.Length;i++){
                    var c=centers[i];
                    var tangent=i==0?(centers[1]-centers[0]).normalized:
                                i==centers.Length-1?(centers[i]-centers[i-1]).normalized:
                                (centers[i+1]-centers[i-1]).normalized;
                    var across=new Vector3(-tangent.y,tangent.x,0)*widths[i];
                    vertices.Add(c-across);vertices.Add(c+across);
                    uv2.Add(new Vector2(i/(float)(centers.Length-1),0));
                    uv2.Add(new Vector2(i/(float)(centers.Length-1),1));
                }
                for(int i=0;i<centers.Length-1;i++){
                    int a=first+i*2;
                    faces.Add(a);faces.Add(a+1);faces.Add(a+3);
                    faces.Add(a);faces.Add(a+3);faces.Add(a+2);
                }
            }
            Vector3 P(float x,float y,float z)=>new Vector3(sign*x,y,z);
            // Several tapered translucent blades form one broad energy wing.
            // Their overlap gives the soft flame-like body seen in the flight
            // reference without making a solid triangular sail.
            AddRibbon(new[]{P(.02f,-.05f,-.08f),P(.10f,-.34f,-.09f),P(.20f,-.76f,-.10f),P(.32f,-1.16f,-.12f)},
                      new[]{.035f,.12f,.10f,.006f});
            AddRibbon(new[]{P(.03f,-.08f,-.075f),P(.24f,-.38f,-.085f),P(.43f,-.82f,-.095f),P(.58f,-1.25f,-.115f)},
                      new[]{.030f,.13f,.10f,.005f});
            AddRibbon(new[]{P(.015f,-.10f,-.07f),P(-.10f,-.40f,-.08f),P(-.22f,-.79f,-.09f),P(-.30f,-1.12f,-.11f)},
                      new[]{.022f,.10f,.07f,.004f});
            AddRibbon(new[]{P(.02f,-.06f,-.065f),P(-.16f,-.30f,-.08f),P(-.32f,-.63f,-.095f),P(-.44f,-.96f,-.11f)},
                      new[]{.018f,.07f,.05f,.003f});
            var mesh=Own(new Mesh());mesh.name="Tengu."+(left?"L":"R")+".SweptBlueWing";
            mesh.vertices=vertices.ToArray();mesh.uv=uv2.ToArray();mesh.triangles=faces.ToArray();
            mesh.RecalculateNormals();mesh.RecalculateBounds();return mesh;
        }
        Renderer MakeFlameRenderer(bool left){
            var t=left?tengu.GlowLeft:tengu.GlowRight;
            var filter=t.gameObject.AddComponent<MeshFilter>();filter.sharedMesh=MakeFlameMesh(left);
            var renderer=t.gameObject.AddComponent<MeshRenderer>();renderer.sharedMaterial=mat;renderer.enabled=false;
            return renderer;
        }
        var haloLeft=MakeFlameRenderer(true);
        var haloRight=MakeFlameRenderer(false);
        tengu.BindGlow(leftRenderer,rightRenderer,haloLeft,haloRight);
        Plugin.Note($"Tengu blue wing glow ready ({leftIndices.Count/3}+{rightIndices.Count/3} triangles).");
    }
    // Keep the train relative to the hips, lifting each front panel toward its own knee.
    private void Dress(float dt)
    {
        var inv=Quaternion.Inverse(pelvis.rotation*pelvisBind);
        float Step(Transform knee,Transform panel){
            var d=inv*(knee.position-panel.position);
            return Math.Clamp(MathF.Atan2(d.z,Math.Max(.05f,-d.y))*57.29578f+2.06f,-65,78);
        }
        var left=Step(kneeL,frontL);var right=Step(kneeR,frontR);
        float Raise(float here,float there)=>Math.Max(0,Math.Max(here,there*.38f)-6)*.72f;
        frontL.localRotation=pelvisBind*Quaternion.Euler(-Raise(left,right),0,0);
        frontR.localRotation=pelvisBind*Quaternion.Euler(-Raise(right,left),0,0);
        var trail=Math.Min(23f,Math.Max(0,-Math.Min(left,right)-8)*.80f)+Math.Max(0,swing.x)*.20f;
        // A bent knee can send the heel past the train even when the thigh is vertical.
        float Heel(Transform ankle){
            var d=inv*(ankle.position-pelvis.position);
            return Math.Clamp(MathF.Atan2(-d.z,Math.Max(.12f,-d.y))*57.29578f-15f,0f,36f);
        }
        trail=Math.Max(trail,Math.Max(Heel(footL),Heel(footR)));
        skirt.Step(Root.transform,pelvis,pelvisBind,left,right,Raise(left,right),Raise(right,left),trail,dt);
        float trainMotion=1f-skirt.SprintLock;
        train.localRotation=pelvisBind*Quaternion.Euler(trail*trainMotion,0,swing.z*.24f*trainMotion);
    }
    static float Fade(float t){t=Math.Clamp(t,0f,1f);return t*t*(3f-2f*t);}
    // Keep the original three joints and their entire motion. Each gets
    // two children at the same pivot for a vertical offset at the ends.
    private void BindEnds(Vector3[] p,BoneWeight[] weights,string[] labels,Vector3 anchor,
                          ref Transform[] joints,ref Matrix4x4[] binds)
    {
        int start=joints.Length;
        int[] source={Array.IndexOf(labels,"HairA"),Array.IndexOf(labels,"HairB"),Array.IndexOf(labels,"HairC")};
        tipJoints=new Transform[2*source.Length];
        Array.Resize(ref joints,start+tipJoints.Length);
        Array.Resize(ref binds,joints.Length);
        for(int k=0;k<tipJoints.Length;k++){
            int parent=source[k/2];
            joints[start+k]=tipJoints[k]=Attach("Tip"+k,joints[parent],Vector3.zero);
            binds[start+k]=binds[parent];
        }
        int count=0;
        for(int i=0;i<p.Length;i++){
            var w=weights[i];
            int slot=Array.IndexOf(source,w.m_BoneIndex0);
            if(slot<0 || w.m_Weight0<.5f || w.m_Weight2>0 || w.m_Weight3>0)continue;
            // Blend the exposed layer and the free sides. Project the
            // rest positions onto the vertical at a typical sprint lean.
            // The lowest, central strands need all their train clearance.
            var v=p[i]-anchor;
            float outer=Fade((Math.Abs(v.x)-.245f)/.22f);
            float high=Fade((.54f*v.y-.84f*v.z+.125f)/.285f);
            float flex=(outer+(1-outer)*high)*Fade((1.33f-p[i].y)/.265f)
                       *Fade((p[i].y-.765f)/.21f);
            if(flex<=0)continue;
            // Borrow no more than half a weight from the strongest joint.
            // Both children inherit the same pivot. The low side strands
            // skim the skirt. Keep the long centre arc continuous instead
            // of dropping its middle and leaving an upturned end.
            int a=w.m_BoneIndex0,b=w.m_BoneIndex1,c=start+2*slot,d=c+1;
            float skirtEdge=Fade((Math.Abs(v.x)-.11f)/.25f)*Fade((1.10f-p[i].y)/.20f);
            float wc=.5f*flex*skirtEdge,wd=.5f*flex-wc;
            float wa=w.m_Weight0-.5f*flex,wb=w.m_Weight1;
            static void Sort(ref int i,ref int j,ref float x,ref float y){
                if(y>x){(i,j)=(j,i);(x,y)=(y,x);}
            }
            Sort(ref a,ref b,ref wa,ref wb);Sort(ref c,ref d,ref wc,ref wd);
            Sort(ref a,ref c,ref wa,ref wc);Sort(ref b,ref d,ref wb,ref wd);Sort(ref b,ref c,ref wb,ref wc);
            weights[i]=new BoneWeight{m_BoneIndex0=a,m_BoneIndex1=b,m_BoneIndex2=c,m_BoneIndex3=d,
                m_Weight0=wa,m_Weight1=wb,m_Weight2=wc,m_Weight3=wd};
            count++;
        }
        Plugin.Note($"Agnes hair ends: {count} vertices.");
    }
    private void RelaxEnds(float dt)
    {
        var actor=Root.transform;
        float scale=Math.Max(.01f,Math.Abs(actor.lossyScale.y));
        var root=actor.position;
        runAmount+=(Fade((flow.Speed-1.4f)/2.2f)-runAmount)*(1-MathF.Exp(-17f*dt));
        var up=actor.up;
        // Average the two sides so a raised shoulder cannot rock the
        // lengths sideways as the running lock engages or releases.
        float tilt=Vector3.Dot(up,hairA.right)*.79f;
        float rise=.705f-Vector3.Dot(up,hairC.up);
        float height=Vector3.Dot(up,pelvis.position-root)/scale;
        float active=runAmount*Fade((height-.53f)/.18f)*Fade((Vector3.Dot(up,hairA.up)-.13f)/.30f);
        float follow=1-MathF.Exp(-34f*dt);
        float Drop(float current,float angle){
            float target=Math.Max(flow.OuterDrop,.148f*active*Fade(angle/.69f));
            float next=current+(target-current)*follow;
            return next<.00005f || runAmount==0 ? 0 : next;
        }
        dropLeft=Drop(dropLeft,rise-tilt);
        dropRight=Drop(dropRight,rise+tilt);
        float baseline=.5f*(dropLeft+dropRight);
        for(int k=0;k<tipJoints.Length;k+=2){
            // World vertical only. Double the offset to undo the half weight.
            var down=tipJoints[k].parent.InverseTransformVector(up*(-2f*scale));
            tipJoints[k].localPosition=down*baseline;
            tipJoints[k+1].localPosition=down*(baseline+flow.LayerDrop);
        }
    }
    internal void ResetHair()
    {
        flow?.Reset();
        if(!IsAgnes)return;
        lastPos=hairA.position;
        velocity=swing=Vector3.zero;
        runAmount=dropLeft=dropRight=0;
        foreach(var joint in tipJoints)joint.localPosition=Vector3.zero;
    }
    public void Animate()=>StepMotion(Time.deltaTime);
    internal void StepMotion(float frameTime)
    {
        if(hela!=null){hela.Step();flow.Step(frameTime,0);}
        else if(tengu!=null){tengu.Step(frameTime);tengu.ShowGlow(Visual.enabled);}
        else StepLongHair(frameTime);
        if(blink && Time.time>nextBlink)
        {
            var f=(Time.time-nextBlink)/.16f;
            Visual.SetBlendShapeWeight(0,Math.Max(0,1-Math.Abs(f*2-1))*100);
            if(f>=1)nextBlink=Time.time+3.2f+.85f*MathF.Sin(Time.time);
        }
    }
    private void StepLongHair(float frameTime)
    {
        // Don't replace the stabilized rotation with the raw chest pose on pause.
        if(IsAgnes && frameTime<=0)return;
        // Keep the root on the head, but stop a raised chin from driving the long
        // strands into the jacket. Work in chest space so the limit rolls with Arrisa.
        var back=chest.rotation*chestBind;
        var waist=Quaternion.Inverse(back)*(pelvis.TransformPoint(waistGuide)-hairA.position);
        // The inner strands already slope back by about eight degrees at rest.
        var lift=Math.Clamp(MathF.Atan2(-waist.z,Math.Max(.1f,-waist.y))*57.29578f-7f,0f,25f);
        hairA.rotation=Quaternion.RotateTowards(back,head.rotation*headBind,2f)*Quaternion.Euler(lift,0,0);
        var dt=Math.Min(.033f,frameTime);
        if(dt<=0)return;
        var pos=hairA.position;
        var move=Root.transform.InverseTransformDirection((pos-lastPos)/dt);lastPos=pos;
        if(move.sqrMagnitude>280)move=Vector3.zero;
        var goal=new Vector3(Math.Clamp(move.z*2.3f+move.y*.42f,-4,13),0,Math.Clamp(-move.x*2,-10,10));
        velocity+=((goal-swing)*95f-velocity*14f)*dt;swing+=velocity*dt;
        if(IsAgnes){
            flow.Step(frameTime,swing.z,Math.Max(-.5f,swing.x));
            Dress(Math.Min(.067f,frameTime));
            RelaxEnds(frameTime);
        }else{
            var tips=new Vector3(Math.Max(-.5f,swing.x),0,swing.z);
            hairB.localRotation=Quaternion.Euler(tips);hairC.localRotation=Quaternion.Euler(tips*.65f);
            ribbon.localRotation=headBind*Quaternion.Euler(swing*1.25f);
        }
    }
}
