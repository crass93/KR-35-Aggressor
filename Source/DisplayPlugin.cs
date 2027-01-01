// KR-35 R34.11. Only two reversible changes to a live, identified instrument canvas.
// The plugin never changes the donor, BootHandler, aircraft, shared render target or video.
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using BepInEx;
using UnityEngine;
using UnityEngine.UI;
using U = UnityEngine.Object;
[assembly: AssemblyVersion("0.34.11.0")]

namespace KR35.Instruments {
    [BepInPlugin("kr35.aggressor.displayart", "KR-35 Display Art", "0.34.11")]
    public sealed class DisplayPlugin : BaseUnityPlugin {
        const string Prefix="[KR35 Displays] ";
        readonly List<Display> live=new List<Display>();
        Type bootType;
        Artwork art;
        float nextScan;
        bool stopped;
        internal static void Note(string message) { Debug.Log(Prefix+message); }
        internal static void Warn(string message) { Debug.LogWarning(Prefix+message); }

        void Awake() {
            bootType=Type.GetType("BootHandler, Assembly-CSharp",false);
            if (bootType==null || !typeof(Component).IsAssignableFrom(bootType)) {
                stopped=true;
                Warn("BootHandler unavailable. Stock screens retained.");
                return;
            }
            Note("R34.11 ready. Waiting for native KR-35 instruments.");
        }
        void FindDisplays() {
            // Include the inactive BootScreen used by hot starts and after boot.
            U[] handlers=U.FindObjectsOfType(bootType,true);
            for (int i=0;i<handlers.Length;i++) {
                Component b=handlers[i] as Component;
                if (!b) continue;
                bool known=false;
                for (int j=0;j<live.Count;j++) if (live[j].boot==b) { known=true; break; }
                if (known) continue;
                var screen=Display.Open(b);
                if (screen!=null) live.Add(screen);
            }
        }
        void LateUpdate() {
            if (stopped) return;
            try {
                float now=Time.unscaledTime;
                if (now>=nextScan) {
                    FindDisplays();
                    nextScan=now+(live.Count==0 ? .25f : 1.5f);
                }
                for (int i=live.Count-1;i>=0;i--) {
                    Display screen=live[i];
                    if (!screen.Exists()) {
                        screen.Restore();
                        live.RemoveAt(i);
                        nextScan=0;
                    } else {
                        screen.Tick(now,ref art);
                    }
                }
                if (live.Count==0 && art!=null) { art.Release(); art=null; }
            } catch (Exception ex) {
                stopped=true;
                Warn("Art disabled for this session. "+ex.GetType().Name+" "+ex.Message);
                Clear();
            }
        }
        void Clear() {
            for (int i=0;i<live.Count;i++) {
                try { live[i].Restore(); } catch (Exception e) { Warn(e.Message); }
            }
            live.Clear();
            if (art!=null) { art.Release(); art=null; }
            nextScan=0;
        }
        void OnDisable() { Clear(); }
        void OnDestroy() { Clear(); }
    }

    // Only read instance fields on this screen and the aircraft directly linked to it.
    internal static class Scope {
        internal const BindingFlags Local=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
        internal static object Read(object obj,string name) {
            if (obj==null) return null;
            for (Type t=obj.GetType();t!=null && t!=typeof(MonoBehaviour) && t!=typeof(object);t=t.BaseType) {
                FieldInfo f=t.GetField(name,Local|BindingFlags.DeclaredOnly);
                if (f!=null) return f.GetValue(obj);
            }
            return null;
        }
        static string Key(string value) {
            if (String.IsNullOrEmpty(value)) return "";
            var clean=new StringBuilder(value.Length);
            bool tag=false;
            for (int i=0;i<value.Length;i++) {
                char c=value[i];
                if (c=='<') tag=true;
                if (c=='>') {tag=false;continue;}
                if (tag) continue;
                if (c>='a' && c<='z') c=(char)(c-'a'+'A');
                if ((c>='A' && c<='Z') || (c>='0' && c<='9')) clean.Append(c);
            }
            return clean.ToString();
        }
        static bool KR(string key) {
            return key=="KR35" || key=="KR35AGGRESSOR" || key=="KR35AGGRESSOR34" ||
                   key=="KR35FLIGHT" || key=="KR35FLIGHTCLONE";
        }
        // Positive only on an exact token. Ignore OS build numbers, pilot names and HUD text.
        internal static int Title(string value) {
            string key=Key(value);
            int start=key.IndexOf("LOADING",StringComparison.Ordinal);
            if (start>=0) key=key.Substring(start+7);
            int end=key.IndexOf("KPRFL",StringComparison.Ordinal);
            if (end>=0) key=key.Substring(0,end);
            if (KR(key)) return 1;
            if (key.Length==0 || key=="PLATFORMNAME") return 0;
            return (end>=0 || key.StartsWith("KR67",StringComparison.Ordinal) ||
                    key=="IFRIT" || key=="MULTIROLE1") ? -1 : 0;
        }
        static bool Marker(Transform t) {
            for (int depth=0;t && depth<20;t=t.parent,depth++) {
                string name=t.name;
                if (name=="KR35_Display_Front_Tactical" || name=="KR35_Flight" ||
                    name=="KR35_Flight(Clone)" || name=="KR35_Flight (Clone)") return true;
            }
            return false;
        }
        static int Aircraft(object obj) {
            var c=obj as Component;
            var go=obj as GameObject;
            if (!c && !go) return 0;
            if (Marker(c ? c.transform : go.transform)) return 1;
            var definition=Read(obj,"definition");
            if (definition!=null) {
                string key=Key(Read(definition,"jsonKey") as string);
                if (key.Length!=0) return KR(key) ? 1 : -1;
                key=Key(Read(definition,"code") as string);
                if (key.Length!=0) return KR(key) ? 1 : -1;
            }
            var rend=Read(obj,"cockpitRenderers") as U[];
            if (rend!=null) for (int i=0;i<rend.Length;i++)
                if (rend[i] && rend[i].name=="KR35_Display_Front_Tactical") return 1;
            if (c && c.GetType().Name=="Aircraft") return -1;
            return 0;
        }
        internal static int Attached(Component b,Component[] readers) {
            if (Marker(b.transform)) return 1;
            int match=0;
            for (int i=-1;i<readers.Length;i++) {
                Component r=i<0 ? b : readers[i];
                if (!r) continue;
                object ac=Read(r,"aircraft") ?? Read(r,"_aircraft") ?? Read(r,"<Aircraft>k__BackingField");
                int candidate=Aircraft(ac);
                if (candidate<0) return -1;
                if (candidate>0) match=1;
                var screen=Read(r,"tacScreenRender") as Component;
                if (screen && screen.name=="KR35_Display_Front_Tactical") match=1;
            }
            return match;
        }
    }

    internal sealed class Display {
        internal Component boot;
        Transform canvas;
        Image profile;
        RawImage video;
        Component title,player;
        PropertyInfo textProperty,timeProperty;
        Component[] readers;
        Artwork.Playback frames;
        bool chosen,profileHeld,videoHeld,profileConflict,videoConflict,logged,reported;
        Sprite ours;
        Texture previous;
        string lastTitle;
        int fromTitle,fromAircraft;
        float nextIdentity,elapsed,seenAt;
        internal static Display Open(Component b) {
            Transform canvas=b.transform.parent;
            if (!canvas || !canvas.parent || !canvas.gameObject.activeInHierarchy) return null;
            Transform raw=b.transform.Find("BootContent/BootVideo");
            Transform right=canvas.Find("MainRight/WeaponPanel/frontProfile");
            if (!raw || !right) return null;
            RawImage image=raw.GetComponent(typeof(RawImage)) as RawImage;
            Image profile=right.GetComponent(typeof(Image)) as Image;
            if (!image || !profile) return null;
            var linked=Scope.Read(b,"bootVideoImage") as Component;
            if (linked && linked!=image) return null;
            var player=Scope.Read(b,"bootVideoPlayer") as Component;
            if (player && player.transform!=raw) return null;
            var title=Scope.Read(b,"bootTitle") as Component;
            var d=new Display();
            d.boot=b;d.canvas=canvas;d.video=image;d.profile=profile;d.title=title;d.player=player;
            d.readers=canvas.parent.GetComponents(typeof(MonoBehaviour));
            if (title) d.textProperty=title.GetType().GetProperty("text",Scope.Local);
            if (player) d.timeProperty=player.GetType().GetProperty("time",Scope.Local);
            d.seenAt=Time.unscaledTime;
            d.nextIdentity=-1;
            return d;
        }
        internal bool Exists() {
            return boot && canvas && canvas.gameObject.activeInHierarchy && profile && video &&
                boot.transform.parent==canvas && profile.transform.IsChildOf(canvas) && video.transform.IsChildOf(canvas);
        }
        bool IsAggressor(float now) {
            string current=null;
            if (title) current=textProperty!=null ? textProperty.GetValue(title,null) as string :
                (Scope.Read(title,"m_text") as string ?? Scope.Read(title,"text") as string);
            bool changed=lastTitle!=current;
            if (changed) {
                lastTitle=current;
                fromTitle=Scope.Title(current);
            }
            if (changed || now>=nextIdentity) {
                fromAircraft=Scope.Attached(boot,readers);
                nextIdentity=now+(chosen || fromTitle<0 ? .6f : .2f);
            }
            if (fromTitle==0 && fromAircraft==0 && !reported && now-seenAt>3f) {
                DisplayPlugin.Warn("No confirmed aircraft on this canvas. Keeping native graphics.");
                reported=true;
            }
            // A positive result must never overrule a contradictory aircraft ID.
            return fromAircraft>=0 && fromTitle>=0 && (fromAircraft>0 || fromTitle>0);
        }
        double Clock() {
            if (player && timeProperty!=null) {
                object time=timeProperty.GetValue(player,null);
                if (time is double && (double)time>0) return (double)time;
                if (time is float && (float)time>0) return (float)time;
            }
            return elapsed;
        }
        internal void Tick(float now,ref Artwork art) {
            if (!IsAggressor(now)) {
                if (chosen) Restore();
                return;
            }
            if (!chosen) {
                if (art==null || !art.stores) art=new Artwork();
                chosen=true;
                DisplayPlugin.Note("KR-35 matched to the native instrument canvas.");
            }
            if (profileHeld && profile.overrideSprite!=ours) {
                profileHeld=false;profileConflict=true;
            }
            if (!profileHeld && !profileConflict) {
                Sprite old=profile.overrideSprite;
                if (old && old!=profile.sprite) {
                    profileConflict=true;
                    DisplayPlugin.Warn("Existing stores override retained.");
                } else {
                    ours=art.stores;
                    profile.overrideSprite=ours;
                    profileHeld=true;
                    DisplayPlugin.Note("Stores silhouette active.");
                }
            }
            if (!video.isActiveAndEnabled || !video.gameObject.activeInHierarchy) {
                if (frames!=null) StopVideo();
                return;
            }
            if (videoConflict) return;
            if (videoHeld && video.texture!=frames.texture) {
                // Yield to a subsequent change of image, including a third-party override.
                StopVideo();videoConflict=true;
                return;
            }
            if (frames==null) {
                // Both stock slots point to the same target. Respect another mod's
                // private RawImage, even if it won the race before our first frame.
                if (player) {
                    var target=player.GetType().GetProperty("targetTexture",Scope.Local);
                    Texture original=target==null ? null : target.GetValue(player,null) as Texture;
                    if (original && video.texture && video.texture!=original) {
                        videoConflict=true;
                        DisplayPlugin.Warn("Existing startup image override retained.");
                        return;
                    }
                }
                frames=new Artwork.Playback();
            }
            frames.Show(art,Clock());
            elapsed+=Time.deltaTime;
            if (!videoHeld) {
                previous=video.texture;
                video.texture=frames.texture;
                videoHeld=true;
                if (!logged) { logged=true;DisplayPlugin.Note("Startup projection active. Native clock retained."); }
            }
        }
        void StopVideo() {
            if (frames!=null) {
                if (videoHeld && video && video.texture==frames.texture) video.texture=previous;
                frames.Release();
            }
            frames=null; previous=null; videoHeld=false; elapsed=0;
        }
        internal void Restore() {
            StopVideo();
            if (profileHeld && profile && profile.overrideSprite==ours) profile.overrideSprite=null;
            if (chosen) DisplayPlugin.Note("Released KR-35 graphics.");
            chosen=false;profileHeld=false;profileConflict=false;videoConflict=false;logged=false;ours=null;
        }
    }
}
