// R34.11. The projection is pre-rendered from the KR-35 mesh.
// Unity's stock video keeps its own target, playback, events and timing.
using System;
using System.IO;
using System.Reflection;
using UnityEngine;
using U = UnityEngine.Object;

namespace KR35.Instruments {
    internal sealed class Artwork {
        const int W=640, H=320, N=150;
        readonly int[] index=new int[N+1];
        readonly byte[] colors, data;
        readonly Texture2D plate;
        internal readonly Sprite stores;
        internal Artwork() {
            byte[] front;
            using (var b=new BinaryReader(typeof(Artwork).Assembly.GetManifestResourceStream("KR35.frames"))) {
                Check(b.ReadInt32()==0x3533524b && b.ReadInt32()==W && b.ReadInt32()==H &&
                      b.ReadInt32()==N && b.ReadInt32()==1024 && b.ReadInt32()==256);
                front=b.ReadBytes(1024*256*4);
                colors=b.ReadBytes(768);
                for (int i=0;i<=N;i++) index[i]=b.ReadInt32();
                Check(index[0]==0 && index[N]>0 && index[N] <= N*(W+4)*H);
                data=b.ReadBytes(index[N]);
                Check(data.Length==index[N] && b.BaseStream.Position==b.BaseStream.Length);
                for (int i=0;i<N;i++) {
                    int p=index[i];
                    for (int y=0;y<H;y++) {
                        int start=Word(p), end=Word(p+2);
                        Check(start<=end && end<=W);
                        p+=4+end-start;
                    }
                    Check(p==index[i+1]);
                }
            }
            plate=Make(1024,256,TextureFormat.RGBA32,"KR35 Stores");
            try {
                plate.LoadRawTextureData(front);
                plate.Apply(false,true);
                stores=Sprite.Create(plate,new Rect(0,0,1024,256),new Vector2(.5f,.5f),
                    100f,0u,SpriteMeshType.FullRect,new Vector4(),false);
                Check(stores!=null);
                stores.name="KR35 Front";
            } catch { Release(); throw; }
        }
        static void Check(bool ok) {
            if (!ok) throw new InvalidOperationException("Invalid KR-35 display artwork.");
        }
        static Texture2D Make(int w,int h,TextureFormat format,string name) {
            var t=new Texture2D(w,h,format,false);
            t.name=name;
            t.wrapMode=TextureWrapMode.Clamp;
            t.filterMode=FilterMode.Bilinear;
            return t;
        }
        int Word(int p) { return data[p] | (data[p+1]<<8); }

        // One reusable texture per live display. No frame-by-frame texture creation.
        internal sealed class Playback {
            internal Texture2D texture;
            readonly byte[] buffer=new byte[W*H*3];
            int last=-1;
            internal void Show(Artwork art, double seconds) {
                int frame=seconds>=5 ? N-1 : seconds>0 ? (int)(seconds*30) : 0;
                if (!texture) {
                    texture=Make(W,H,TextureFormat.RGB24,"KR35 Startup");
                    last=-1;
                }
                if (frame==last) return;
                int p=art.index[frame];
                Array.Clear(buffer,0,buffer.Length);
                for (int y=0;y<H;y++) {
                    int x=art.Word(p), right=art.Word(p+2);
                    p+=4;
                    int dst=3*(W*y+x);
                    for (;x<right;x++) {
                        int src=3*art.data[p++];
                        buffer[dst++]=art.colors[src];
                        buffer[dst++]=art.colors[src+1];
                        buffer[dst++]=art.colors[src+2];
                    }
                }
                texture.LoadRawTextureData(buffer);
                texture.Apply(false,false);
                last=frame;
            }
            internal void Release() { if (texture) U.Destroy(texture); }
        }
        internal void Release() {
            if (stores) U.Destroy(stores);
            if (plate) U.Destroy(plate);
        }
    }
}
