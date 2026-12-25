using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using BepInEx.Unity.IL2CPP;
using BepInEx.Logging;
using BepInEx.Configuration;
using UnityEngine;
using UnityEngine.InputSystem;
namespace ShizunaSkin;
[BepInPlugin("local.ailimit.shizuna","Shizuna Skin","1.0.2")]
public sealed class Plugin: BasePlugin
{
    static ManualLogSource logger;
    internal static ConfigEntry<bool> Show;
    internal static string Data;
    internal static void Note(string msg)=>logger.LogInfo(msg);
    public override void Load()
    {
        logger=Log;
        Data=Path.Combine(Path.GetDirectoryName(typeof(Plugin).Assembly.Location),"Model");
        Show=Config.Bind("Skin","Enabled",true,"F8 toggles the local character skin.");
        Note("Shizuna loaded. F8 toggles. Original weapons retained.");
        AddComponent<Watcher>();
    }
}
public sealed class Watcher : MonoBehaviour
{
    public Watcher(IntPtr pointer):base(pointer){}
    public void Update()
    {
        try {
            Driver.Tick();
        }
        catch(Exception e){Driver.Fail(e);}
    }
    public void LateUpdate()
    {
        try {Driver.Late();}
        catch(Exception e){Driver.Fail(e);}
    }
    public void OnDestroy(){Driver.Reset();}
}
internal static class Driver
{
    static Skin skin;
    static Player actor;
    static Renderer body;
    static bool showing;
    static int lastEquipped;
    static float nextCheck;
    static SkinnedMeshRenderer[] faceParts;
    static float retry;
    static bool key;
    static bool inputOK=true;
    static readonly List<Renderer> hidden=new();
    static void Hide(Renderer part)
    {
        if(!part||part==skin.Visual||part.forceRenderingOff)return;
        var w=actor.CurrentWeapon?.Root; var spare=actor.ReserveWeapon?.Root;
        if((w && part.transform.IsChildOf(w.transform))||(spare && part.transform.IsChildOf(spare.transform)))return;
        if(!hidden.Contains(part))hidden.Add(part);
        part.forceRenderingOff=true;
    }
    static void Mask(EquipmentAvatarInfo item, bool primary=false)
    {
        if(item==null)return;
        var pieces=item.SkinnedMeshRenderer;
        if(pieces!=null)for(int i=0;i<pieces.Count;i++){
            var r=pieces[i];
            if(primary && r && i==0)body=r;
            Hide(r);
        }
        var extra=item.ExtendRenderer;
        if(extra!=null)for(int i=0;i<extra.Count;i++)Hide(extra[i]);
    }
    static void Restore()
    {
        showing=false;
        if(skin!=null && skin.Root)skin.Root.SetActive(false);
        foreach(var r in hidden)if(r)r.forceRenderingOff=false;
        hidden.Clear();
    }
    internal static void Reset()
    {
        Restore();
        skin?.Dispose();skin=null;actor=null;body=null;faceParts=null;
    }
    internal static void Fail(Exception e)
    {
        Reset();
        if(Time.unscaledTime>=retry){Plugin.Note("Restored Arrisa after error. "+e);retry=Time.unscaledTime+10;}
    }
    internal static void Tick()
    {
        if(inputOK)try{
            var kb=Keyboard.current;
            bool down=kb!=null && kb.f8Key.isPressed;
            if(down&&!key){Plugin.Show.Value=!Plugin.Show.Value;Plugin.Note("Shizuna "+(Plugin.Show.Value?"on":"off"));retry=0;}
            key=down;
        }catch(Exception e){inputOK=false;Plugin.Note("F8 unavailable. "+e.Message);}

        if(Time.unscaledTime<retry)return;
        var controller=LocalPlayerController.Instance;
        var p=controller?controller.MainActor:null;
        Sync(p,Plugin.Show.Value);
    }
    internal static void Sync(Player p,bool enabled)
    {
        if(skin!=null && (!actor||actor!=p||!skin.Root||!skin.Visual||!skin.Skeleton))Reset();
        if(!enabled){if(showing)Restore();return;}
        if(!p||showing||p.EquipmentBodyInfo?.SkinnedMeshRenderer==null||p.EquipmentBodyInfo.SkinnedMeshRenderer.Count<1)return;
        if(skin==null){
            actor=p;
            skin=new Skin(Plugin.Data);
            skin.Build(p.transform);
            var faces=new List<SkinnedMeshRenderer>();
            foreach(var r in actor.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if(r && (r.name=="Face"||r.name=="c_Arrisa_Face"||r.name=="magic arm112"))faces.Add(r);
            faceParts=faces.ToArray();
        }
        showing=true;
        Refresh();
        skin.Root.SetActive(true);
        Plugin.Note($"Attached to {p.name}. Masked {hidden.Count} character renderers.");
    }
    static void Refresh()
    {
        hidden.RemoveAll(r=>!r);
        Mask(actor.EquipmentBodyInfo,true);
        Mask(actor.EquipmentHeadInfo);Mask(actor.EquipmentAccessoriesInfo);Mask(actor.EquipmentMagicArmInfo);
        Hide(actor.MagicHandRender);
        if(actor.FaceController)Hide(actor.FaceController._SkinnedMeshRenderer);
        foreach(var r in faceParts)Hide(r);
        lastEquipped=Outfit();
        nextCheck=Time.unscaledTime+.35f;
        if(body)skin.Visual.renderingLayerMask=body.renderingLayerMask;
    }
    static int Outfit() => HashCode.Combine(actor.EquipmentBodyInfo?.EquipmentDefineId,actor.EquipmentHeadInfo?.EquipmentDefineId,actor.EquipmentAccessoriesInfo?.EquipmentDefineId);
    internal static void Late()
    {
        if(!showing||skin==null||!actor||!skin.Root)return;
        if(Time.unscaledTime>=nextCheck||!body||Outfit()!=lastEquipped)Refresh();
        int layer=body?body.gameObject.layer:actor.gameObject.layer;
        if(skin.Root.layer!=layer)skin.Root.layer=layer;
        skin.Visual.enabled=!actor._IsHide;
        skin.Animate();
    }
}
