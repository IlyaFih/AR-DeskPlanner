using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.EnhancedTouch;
using FingerTouch = UnityEngine.InputSystem.EnhancedTouch.Touch;
using Phase = UnityEngine.InputSystem.TouchPhase;

namespace DeskPlanner
{
    /// <summary>Shared interaction logic for AR and the editor's studio preview.</summary>
    public sealed class Planner : MonoBehaviour
    {
        public ArPlacement AR;
        public PlannerUI UI;
        public Transform Table, Desk;
        public Transform[] Items;
        public Layout Data { get; private set; } = new Layout();
        public Result Validation { get; private set; }
        public int Selected { get; private set; }
        public int View { get; private set; }
        public bool Contours { get; private set; }
        public bool TurningDesk { get; private set; }
        public int Fps { get; private set; }
        public List<string> Names => book.plans.ConvertAll(entry=>entry.name);
        [Serializable] sealed class Entry { public string name; public Layout plan; }
        [Serializable] sealed class Library { public List<Entry> plans = new List<Entry>(); }
        Library book = new Library();
        const string SaveKey="DeskPlanner.v2.plans";
        readonly Color good=new Color(.01f,.75f,.59f), bad=new Color(1,.19f,.09f);
        readonly LineRenderer[] outlines=new LineRenderer[5];
        readonly List<RaycastResult> uiHits=new List<RaycastResult>();
        readonly List<MeshRenderer> studioParts=new List<MeshRenderer>(16);
        MaterialPropertyBlock block;
        Material outlineMat;
        AudioSource speaker;
        AudioClip tap, correct, warning;
        float azimuth=-13f, elevation=23f, radius=2.41f;
        Rect studioViewport;
        float studioAspect, baseVerticalSpan, zoom=1f;
        bool studioDirty=true;
        Vector2Int screenSize;
        ScreenOrientation orientation;
        int fpsCount, lastSize, lastFinish=-1;
        float fpsTime;
        int drag=-2;
        Vector2 startPointer;
        Vector3 startHit;
        Layout snapshot;
        float savedYaw,savedPitch,twistOrigin,twistStart;
        bool twisting, ignoreUntilRelease;
        ArPlacement.Phase lastMode;

        void OnEnable() { EnhancedTouchSupport.Enable(); }
        void OnDisable() { EnhancedTouchSupport.Disable(); }

        void Start()
        {
            Screen.sleepTimeout=SleepTimeout.NeverSleep;
            Application.targetFrameRate=60;
            screenSize=new Vector2Int(Screen.width,Screen.height);
            orientation=Screen.orientation;
            baseVerticalSpan=2f*Mathf.Tan(AR.studioCamera.fieldOfView*Mathf.Deg2Rad*.5f);
            block=new MaterialPropertyBlock();
            speaker=gameObject.AddComponent<AudioSource>();
            speaker.playOnAwake=false;
            tap=Tone(620,450,.095f); correct=Tone(760,1030,.13f); warning=Tone(235,110,.18f);
            AR.Signal=Feedback;
            AR.Notify=message=>{UI.Toast(message);Feedback(false);};
            // Each session owns its runtime meshes. Editor-only previews are stripped when building.
            foreach(var root in new[]{Desk,Items[0],Items[1],Items[2],Items[3],AR.room.transform})
                foreach(Transform child in root)
                    if(child.CompareTag("EditorOnly"))child.gameObject.SetActive(false);
            Furniture.Build(Desk,Items,AR.room.transform,Data.size,Data.finish);
            lastSize=Data.size;
            outlineMat=new Material(Resources.Load<Shader>("Markers"));
            for(int i=0;i<5;i++)
            {
                var outline=new GameObject("Footprint "+i).AddComponent<LineRenderer>();
                outline.transform.SetParent(Table,false);
                outline.sharedMaterial=outlineMat;
                outline.positionCount=4;
                outline.widthMultiplier=.005f;
                outline.loop=true;
                outline.useWorldSpace=false;
                outlines[i]=outline;
            }
            ReadLibrary();
            Aim();
            Apply(false);
            UI.Init(this);
#if UNITY_EDITOR
            // Only the two scripted walkthroughs intentionally start in the studio.
            if (UnityEditor.SessionState.GetBool("DeskPlanner.Recording",false) ||
                UnityEditor.SessionState.GetBool("DeskPlanner.RecordingRoom",false))return;
#endif
            AR.Begin();
        }
        void OnDestroy()
        {
            if(outlineMat)Destroy(outlineMat);
            if(tap)Destroy(tap);if(correct)Destroy(correct);if(warning)Destroy(warning);
        }
        static AudioClip Tone(float f1,float f2,float duration)
        {
            const int rate=24000;
            float[] data=new float[(int)(rate*duration)];
            for(int i=0;i<data.Length;i++)
            {
                float t=(float)i/rate,k=t/duration;
                data[i]=.22f*Mathf.Sin(2*Mathf.PI*t*(f1+.5f*k*(f2-f1)))*Mathf.Exp(-6*k)*Mathf.Min(1,1500*t);
            }
            var clip=AudioClip.Create("Desk feedback",data.Length,1,rate,false);
            clip.SetData(data,0);return clip;
        }
        public void ClickSound(){speaker.PlayOneShot(tap);}
        void Feedback(bool ok){speaker.PlayOneShot(ok?correct:warning);}

        void ReadLibrary()
        {
            if(!PlayerPrefs.HasKey(SaveKey))return;
            try
            {
                var stored=JsonUtility.FromJson<Library>(PlayerPrefs.GetString(SaveKey));
                if(stored?.plans==null)return;
                foreach(var e in stored.plans)
                    if(e?.plan!=null && e.plan.IsValid() && !string.IsNullOrWhiteSpace(e.name))book.plans.Add(e);
            }
            catch(ArgumentException) {Debug.LogWarning("Не удалось прочитать список расстановок.");}
        }
        public bool Save(string name)
        {
            name=(name??"").Trim();
            if(!Validation.ok||name.Length==0||name.Length>32||Names.Contains(name))
            {
                Feedback(false);
                UI.Toast(!Validation.ok?Validation.message:"Укажите новое имя от 1 до 32 символов");
                return false;
            }
            book.plans.Insert(0,new Entry{name=name,plan=Data.Copy()});
            try { PlayerPrefs.SetString(SaveKey,JsonUtility.ToJson(book));PlayerPrefs.Save(); }
            catch(PlayerPrefsException)
            {
                book.plans.RemoveAt(0);Feedback(false);UI.Toast("Нет места для сохранения");return false;
            }
            Feedback(true);UI.Toast("Сохранено • "+name);return true;
        }
        public void Load(string name)
        {
            Entry entry=book.plans.Find(e=>e.name==name);
            if(entry==null||!entry.plan.IsValid()){Feedback(false);UI.Toast("План недоступен");return;}
            Data=entry.plan.Copy();Selected=0;Apply();
            Feedback(true);UI.Toast("Открыт план «"+name+"»");
        }
        public void ResetPlan(){ Data=new Layout();Selected=0;Contours=false;SetView(0);Apply(); }
        public void SetSize(int inches)
        {
            if(inches!=24&&inches!=27&&inches!=32)return;
            var old=Data.Copy();Data.size=inches;Selected=0;FinishEdit(old);
        }
        public void Select(int id){ Selected=Mathf.Clamp(id,0,4);ClickSound();Apply(); }
        public void Shift(int cm)
        {
            if(Selected==4)return;
            var old=Data.Copy();Data.items[Selected].x+=cm*.01f;FinishEdit(old);
        }
        public void Turn(float deg)
        {
            var old=Data.Copy();
            if(Selected==4)Data.yaw=Mathf.DeltaAngle(0,Data.yaw+deg);
            else Data.items[Selected].angle=Mathf.DeltaAngle(0,Data.items[Selected].angle+deg);
            FinishEdit(old);
        }
        public void SetFinish(int index){Data.finish=Mathf.Clamp(index,0,2);ClickSound();Apply();}
        public void SetView(int index)
        {
            View=index;radius=2.41f;zoom=1f;
            azimuth=index==1?-50f:index==2?0:-13f;
            elevation=index==2?76f:index==1?26f:23f;
            if(index==2)radius=1.99f;
            Aim();ClickSound();UI.Refresh();
        }
        public void ToggleContours(){Contours=!Contours;ClickSound();Apply();}
        public void Orbit(float yaw,float pitch)
        {
            View=-1;azimuth=Mathf.Clamp(yaw,-62,62);elevation=Mathf.Clamp(pitch,9f,84f);Aim();
        }
        void Aim()
        {
            var camera=AR.studioCamera;
            var rot=Quaternion.Euler(elevation,-azimuth,0);
            var centre=new Vector3(0,-.085f,0);
            camera.transform.SetPositionAndRotation(centre-rot*Vector3.forward*radius,rot);
            studioDirty=true;
        }

        // viewport is the unobstructed area in bottom-left normalized screen coordinates.
        // Shift the studio frustum instead of moving the camera through a wall on tall displays.
        public void FitStudio(Rect viewport)
        {
            if(AR.Active || viewport.width<=0 || viewport.height<=0)return;
            var camera=AR.studioCamera;
            float aspect=camera.aspect;
            if(aspect<=0)return;
            if(viewport==studioViewport && Mathf.Approximately(aspect,studioAspect))
            {
                // Keep the ray-to-table mapping steady while an item follows a finger.
                if(!studioDirty || (drag>=0 && drag<4) || (twisting && Selected!=4))return;
            }
            Table.GetComponentsInChildren(false,studioParts);
            if(studioParts.Count==0)return;
            Vector2 min=Vector2.positiveInfinity,max=Vector2.negativeInfinity;
            var view=camera.transform.worldToLocalMatrix;
            foreach(var part in studioParts)
            {
                var toCamera=view*part.localToWorldMatrix;
                var bounds=part.localBounds;
                var a=bounds.min;var b=bounds.max;
                for(int i=0;i<8;i++)
                {
                    var p=toCamera.MultiplyPoint3x4(new Vector3((i&1)==0?a.x:b.x,
                        (i&2)==0?a.y:b.y,(i&4)==0?a.z:b.z));
                    if(p.z<=camera.nearClipPlane)return;
                    var slope=new Vector2(p.x/p.z,p.y/p.z);
                    min=Vector2.Min(min,slope);max=Vector2.Max(max,slope);
                }
            }
            var span=max-min;
            float fit=Mathf.Max(span.x/(aspect*viewport.width),span.y/viewport.height);
            float height=Mathf.Max(baseVerticalSpan,fit*1.05f)*zoom;
            float near=camera.nearClipPlane;
            var extent=new Vector2(height*aspect,height)*near;
            var origin=(min+max)*(.5f*near)-Vector2.Scale(viewport.center,extent);
            camera.projectionMatrix=Matrix4x4.Frustum(origin.x,origin.x+extent.x,
                origin.y,origin.y+extent.y,near,camera.farClipPlane);
            studioViewport=viewport;studioAspect=aspect;studioDirty=false;
        }
        void FinishEdit(Layout before)
        {
            var r=Data.Check();
            if(r.outside){UI.Toast(r.message+". Возврат на место");Data=before;}
            Apply();Feedback(r.ok);
        }
        void Apply(bool refresh=true)
        {
            studioDirty=true;
            Validation=Data.Check();
            if(lastSize!=Data.size)
            {
                Furniture.Clear(Items[0]);Furniture.Monitor(Items[0],Data.size);
                lastSize=Data.size;
            }
            if(lastFinish!=Data.finish){Furniture.Finish(Desk,Data.finish);lastFinish=Data.finish;}
            Table.localRotation=Quaternion.Euler(0,Data.yaw,0);
            for(int i=0;i<4;i++)
            {
                ItemPose p=Data.items[i];
                Items[i].SetLocalPositionAndRotation(new Vector3(p.x,0,p.z),Quaternion.Euler(0,p.angle,0));
                bool error=(Validation.mask&(1<<i))!=0;
                block.SetFloat("_Conflict",error?1:0);
                foreach(var r in Items[i].GetComponentsInChildren<MeshRenderer>())r.SetPropertyBlock(block);
                var l=outlines[i];
                l.enabled=error||Selected==i||Contours;
                l.startColor=l.endColor=error?bad:good;
                l.transform.SetLocalPositionAndRotation(new Vector3(p.x,.002f,p.z),Quaternion.Euler(0,i==3?0:p.angle,0));
                float w=i==0?.24f:i==1?.22f:i==2?.44f:.20f;
                float d=i==0?(Data.size==24?.18f:Data.size==27?.22f:.24f):i==1?.44f:i==2?.15f:.20f;
                Rect(l,w,d);
            }
            float width=Data.size==24?.55f:Data.size==27?.62f:.73f;
            var boxes=Items[0].GetComponents<BoxCollider>();
            boxes[0].size=new Vector3(.24f,.018f,Data.size==24?.18f:Data.size==27?.22f:.24f);
            boxes[2].size=new Vector3(width,width*.5625f,.036f);
            boxes[2].center=Vector3.up*(.105f+width*.28125f);
            outlines[4].enabled=Selected==4;
            outlines[4].transform.localPosition=Vector3.up*.003f;
            outlines[4].startColor=outlines[4].endColor=good;
            Rect(outlines[4],1.2f,.60f);
            Physics.SyncTransforms();
            if(refresh)UI.Refresh();
        }
        static void Rect(LineRenderer l,float width,float depth)
        {
            float x=width*.5f,z=depth*.5f;
            l.SetPosition(0,new Vector3(-x,0,-z));l.SetPosition(1,new Vector3(x,0,-z));
            l.SetPosition(2,new Vector3(x,0,z));l.SetPosition(3,new Vector3(-x,0,z));
        }
        bool OverUI(Vector2 screen)
        {
            var es=EventSystem.current;if(!es)return false;
            uiHits.Clear();
            es.RaycastAll(new PointerEventData(es){position=screen},uiHits);
            return uiHits.Count!=0;
        }
        bool DeskPoint(Vector2 screen,out Vector3 p)
        {
            p=Vector3.zero;
            var ray=AR.Current.ScreenPointToRay(screen);
            if(!new Plane(Table.up,Table.position).Raycast(ray,out var distance))return false;
            p=Table.InverseTransformPoint(ray.GetPoint(distance));return true;
        }
        public void PointerDown(Vector2 screen)
        {
            if(OverUI(screen)||!AR.CanEdit)return;
            var ray=AR.Current.ScreenPointToRay(screen);
            int i=-1;
            if(Physics.Raycast(ray,out var h,25,1<<8))
            {
                i=Array.IndexOf(Items,h.transform);
                if(i<0)i=4;
                Select(i);
            }
            if(i<0&&AR.Active)return;
            if(!DeskPoint(screen,out startHit)&&i>=0&&i<4)return;
            drag=i;startPointer=screen;snapshot=Data.Copy();savedYaw=azimuth;savedPitch=elevation;
        }
        public void PointerMove(Vector2 screen)
        {
            if(drag==-2||twisting||snapshot==null)return;
            Vector2 diff=screen-startPointer;
            if(drag==-1)
            {
                Orbit(savedYaw-diff.x*185f/Screen.height,savedPitch-diff.y*145f/Screen.height);UI.Refresh();return;
            }
            if(drag==4)
            {
                Data.yaw=snapshot.yaw+diff.x*120f/Screen.height;
                TurningDesk|=Mathf.Abs(Data.yaw-snapshot.yaw)>1f;
            }
            else if(DeskPoint(screen,out var p))
            {
                Data.items[drag].x=Mathf.Round((snapshot.items[drag].x+p.x-startHit.x)*200f)/200f;
                Data.items[drag].z=Mathf.Round((snapshot.items[drag].z+p.z-startHit.z)*200f)/200f;
            }
            Apply();
        }
        public void PointerUp(bool cancel=false)
        {
            if(snapshot!=null && (drag>=0||twisting))
            {
                if(cancel){Data=snapshot;Apply();}else FinishEdit(snapshot);
            }
            drag=-2;snapshot=null;twisting=false;TurningDesk=false;
        }
        void Update()
        {
            fpsCount++;fpsTime+=Time.unscaledDeltaTime;
            if(fpsTime>=1f){Fps=Mathf.RoundToInt(fpsCount/fpsTime);fpsCount=0;fpsTime=0;}
            var size=new Vector2Int(Screen.width,Screen.height);
            var currentOrientation=Screen.orientation;
            if(screenSize!=size || orientation!=currentOrientation)
            {
                screenSize=size;orientation=currentOrientation;
                PointerUp(true);
                ignoreUntilRelease=FingerTouch.activeTouches.Count>0;
                zoom=1f;studioDirty=true;
                return;
            }
            if(lastMode!=AR.State){lastMode=AR.State;studioDirty=true;PointerUp(true);UI.Refresh();}
            if(!AR.CanEdit||UI.Modal){PointerUp(true);return;}
            var touches=FingerTouch.activeTouches;
            if(touches.Count>=2)
            {
                if(touches[0].phase==Phase.Canceled || touches[1].phase==Phase.Canceled)
                {PointerUp(true);ignoreUntilRelease=true;return;}
                var a=touches[0].screenPosition;var b=touches[1].screenPosition;
                if(ignoreUntilRelease)return;
                float angle=Mathf.Atan2(b.y-a.y,b.x-a.x)*Mathf.Rad2Deg;
                if(!twisting)
                {
                    if(OverUI(a)||OverUI(b)){PointerUp(true);ignoreUntilRelease=true;return;}
                    // A second finger can join a drag. Retain the original layout for cancellation.
                    snapshot??=Data.Copy();
                    twistStart=Selected==4?Data.yaw:Data.items[Selected].angle;
                    twistOrigin=angle;twisting=true;ClickSound();
                }
                float delta=-Mathf.DeltaAngle(twistOrigin,angle);
                if(Selected==4)
                {
                    Data.yaw=twistStart+delta;
                    TurningDesk|=Mathf.Abs(delta)>1f;
                }
                else Data.items[Selected].angle=twistStart+delta;
                Apply();return;
            }
            if(twisting){PointerUp();ignoreUntilRelease=true;}
            if(touches.Count==1)
            {
                if(ignoreUntilRelease)return;
                var t=touches[0];
                if(t.phase==Phase.Began)PointerDown(t.screenPosition);
                else if(t.phase==Phase.Moved)PointerMove(t.screenPosition);
                else if(t.phase==Phase.Ended||t.phase==Phase.Canceled)PointerUp(t.phase==Phase.Canceled);
                return;
            }
            ignoreUntilRelease=false;
            var mouse=Mouse.current;
            if(mouse==null)return;
            var pos=mouse.position.ReadValue();
            if(mouse.leftButton.wasPressedThisFrame)PointerDown(pos);
            else if(mouse.leftButton.isPressed)PointerMove(pos);
            if(mouse.leftButton.wasReleasedThisFrame)PointerUp();
            if(!AR.Active&&Mathf.Abs(mouse.scroll.y.ReadValue())>.01f&&!OverUI(pos))
            {
                zoom=Mathf.Clamp(zoom-Mathf.Sign(mouse.scroll.y.ReadValue())*.05f,.7f,1.35f);
                studioDirty=true;
            }
        }
    }
}

