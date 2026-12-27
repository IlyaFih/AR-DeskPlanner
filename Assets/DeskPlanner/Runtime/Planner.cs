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
        public Layout Data { get; private set; } = Layout.NewPlan();
        public Result Validation { get; private set; }
        public int Selected { get; private set; }
        public int View { get; private set; }
        public bool Contours { get; private set; }
        public bool TurningDesk { get; private set; }
        public int Fps { get; private set; }
        public List<string> Names => book.plans.ConvertAll(entry=>entry.name);
        [Serializable] sealed class Entry { public string name; public Layout plan; }
        [Serializable] sealed class Library
        {
            public int caseFormat;
            public List<Entry> plans = new List<Entry>();
        }
        readonly Library book = new Library { caseFormat=1 };
        const string SaveKey="DeskPlanner.v2.plans";
        readonly Color good=new Color(.01f,.75f,.59f), bad=new Color(1,.19f,.09f);
        readonly LineRenderer[] outlines=new LineRenderer[5+Layout.MaxExtras];
        readonly Transform[] extras=new Transform[Layout.MaxExtras];
        Transform armRoot;
        readonly List<RaycastResult> uiHits=new List<RaycastResult>();
        readonly List<MeshRenderer> studioParts=new List<MeshRenderer>(16);
        MaterialPropertyBlock block;
        Texture2D desktop, desktopLabels;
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
        int lastPcModel, lastVesa;
        bool lastPcOpen;
        // A mounted computer and its display share one editable pose.
        int EditTarget => Selected==1 && Data.pcVesa!=0 ? 0 : Selected;
        float fpsTime;
        int drag=-2;
        Vector2 startPointer;
        Vector3 startHit;
        Layout snapshot;
        float savedYaw,savedPitch,twistOrigin,twistStart;
        bool twisting, ignoreUntilRelease;
        ArPlacement.Phase lastMode;

        // One entry per accepted edit, regardless of the number of frames in a drag.
        // A position in metres is meaningful only relative to the current anchor.
        sealed class Edit
        {
            public string json;
            public int selected;
            public Vector2 offset;
        }
        const int HistoryLimit=50;
        readonly List<Edit> history=new List<Edit>(HistoryLimit+1);
        int cursor=-1;
        public bool CanUndo=>cursor>0;
        public bool CanRedo=>cursor>=0 && cursor<history.Count-1;
        Vector2 deskOffset, startOffset;
        Transform placementRoot;

        void BeginHistory()
        {
            placementRoot=Table.parent;
            deskOffset=Vector2.zero;
            history.Clear();
            cursor=-1;
            Record();
        }
        void Record()
        {
            string json=JsonUtility.ToJson(Data);
            if(cursor>=0 && history[cursor].json==json && history[cursor].offset==deskOffset)return;
            if(CanRedo)history.RemoveRange(cursor+1,history.Count-cursor-1);
            if(history.Count>HistoryLimit)history.RemoveAt(0);
            history.Add(new Edit{json=json,selected=Selected,offset=deskOffset});
            cursor=history.Count-1;
        }
        void CommitEdit(){ Record();Apply(); }
        public void Undo(){ if(CanUndo)Restore(cursor-1); }
        public void Redo(){ if(CanRedo)Restore(cursor+1); }
        void Restore(int index)
        {
            if(!AR.CanEdit || UI.Modal || placementRoot!=Table.parent)return;
            // An interrupted gesture can lose the release event when the window loses focus.
            if(snapshot!=null)PointerUp(true);
            var edit=history[index];
            cursor=index;
            Data=JsonUtility.FromJson<Layout>(edit.json);
            deskOffset=edit.offset;
            Selected=edit.selected;
            UI.ClearNotice();
            Apply();ClickSound();
        }

        void OnEnable() { EnhancedTouchSupport.Enable(); }
        void OnDisable() { EnhancedTouchSupport.Disable(); }
        void OnApplicationFocus(bool focused)
        {
            if(!focused && snapshot!=null)PointerUp(true);
        }

        void Start()
        {
            Screen.sleepTimeout=SleepTimeout.NeverSleep;
            Application.targetFrameRate=60;
            screenSize=new Vector2Int(Screen.width,Screen.height);
            orientation=Screen.orientation;
            baseVerticalSpan=2f*Mathf.Tan(AR.studioCamera.fieldOfView*Mathf.Deg2Rad*.5f);
            block=new MaterialPropertyBlock();
            desktop=Resources.Load<Texture2D>("RepkaDesktop");
            desktopLabels=Resources.Load<Texture2D>("DesktopLabels");
            speaker=gameObject.AddComponent<AudioSource>();
            speaker.playOnAwake=false;
            tap=Tone(620,450,.095f); correct=Tone(760,1030,.13f); warning=Tone(235,110,.18f);
            AR.Signal=Feedback;
            AR.Notify=message=>{UI.Toast(message);Feedback(false);};
            // Each session owns its runtime meshes. Editor-only previews are stripped when building.
            foreach(var root in new[]{Desk,Items[0],Items[1],Items[2],Items[3],AR.room.transform})
                foreach(Transform child in root)
                    if(child.CompareTag("EditorOnly"))child.gameObject.SetActive(false);
            // The inspection camera can be behind a wall in the furnished studio.
            AR.room.layer=29;
#if UNITY_EDITOR
            // The scripted monitor-clearance demonstration uses the reference tower.
            if(UnityEditor.SessionState.GetBool("DeskPlanner.Recording",false) ||
               UnityEditor.SessionState.GetBool("DeskPlanner.RecordingRoom",false)) Data=new Layout();
#endif
            Furniture.Build(Desk,Items,AR.room.transform,Data.size,Data.finish,Data.pcModel,Data.pcOpen);
            lastPcModel=Data.pcModel;
            lastPcOpen=Data.pcOpen;
            SetCaseLayer();
            lastSize=Data.size;
            outlineMat=new Material(Resources.Load<Shader>("Markers"));
            for(int i=0;i<outlines.Length;i++)
            {
                var outline=new GameObject("Footprint "+i).AddComponent<LineRenderer>();
                outline.gameObject.layer=8;
                outline.enabled=false;
                outline.transform.SetParent(Table,false);
                outline.sharedMaterial=outlineMat;
                outline.positionCount=4;
                outline.widthMultiplier=.005f;
                outline.loop=true;
                outline.useWorldSpace=false;
                outlines[i]=outline;
            }
            ReadLibrary();
            BeginHistory();
            Aim();
            Apply(false);
            UI.Init(this);
#if UNITY_EDITOR
            // Automated captures start in the studio.
            if (UnityEditor.SessionState.GetBool("DeskPlanner.BoardCheck",false) ||
                UnityEditor.SessionState.GetBool("DeskPlanner.Recording",false) ||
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
                {
                    if(e?.plan==null || string.IsNullOrWhiteSpace(e.name))continue;
                    if(stored.caseFormat==0) MigrateCase(e.plan);
                    if(e.plan.IsValid())book.plans.Add(e);
                }
            }
            catch(ArgumentException) {Debug.LogWarning("Не удалось прочитать список расстановок.");}
        }
        // 2.3.1 drew Mini-ITX on its right panel with the rear ports to the left.
        // Match that exact pose before validating the legacy footprint.
        public static void MigrateCase(Layout plan)
        {
            if(plan.pcModel!=2 || plan.items==null || plan.items.Length!=4 || plan.items[1]==null)return;
            plan.pcOpen=true;
            plan.pcFace=3;
            plan.items[1].angle=Mathf.DeltaAngle(0,plan.items[1].angle-90);
            if(plan.IsValid())return;
            // A 2.3.0 bare board occupied less space. Try the narrow upright case
            // if the previous space is too small for the new enclosure.
            plan.pcFace=0;
            plan.items[1].angle=Mathf.DeltaAngle(0,plan.items[1].angle+90);
            if(!plan.IsValid() && plan.SetPcModel(1))plan.SetPcModel(2);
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
            Data=entry.plan.Copy();Selected=0;CommitEdit();
            Feedback(true);
            if(Items[1].gameObject.activeSelf)UI.Toast("Открыт план «"+name+"»");
        }
        public void ResetPlan(){ Data=Layout.NewPlan();deskOffset=Vector2.zero;Selected=0;Contours=false;SetView(0);CommitEdit(); }
        public void SetSize(int inches)
        {
            if(inches!=24&&inches!=27&&inches!=32)return;
            var old=Data.Copy();Data.size=inches;Selected=0;FinishEdit(old);
        }
        public Transform ItemTransform(int id)
        {
            if(id<0 || id>=5+Data.ExtraCount)return null;
            return id<4?Items[id]:id==4?Table:extras[id-5];
        }
        public void Select(int id)
        {
            if(id<0 || id>=5+Data.ExtraCount)return;
            if(Selected!=id)UI.ClearNotice();
            Selected=id;
            if(cursor>=0)history[cursor].selected=id;
            ClickSound();Apply();
        }
        public bool AddExtra(string name,int w,int d,int h)
        {
            var next=Data.Copy();
            int id=next.AddExtra(name,w,d,h);
            if(id<0)
            {
                string message=Data.ExtraCount>=Layout.MaxExtras?"Можно добавить не более шести предметов.":
                    string.IsNullOrWhiteSpace(name) || name.Trim().Length>20?"Введите название от 1 до 20 символов.":
                    w>Data.Mm(4,0) || d>Data.Mm(4,1)?"Предмет больше столешницы. Уменьшите размеры.":
                    "Проверьте название и размеры предмета.";
                UI.Toast(message);Feedback(false);return false;
            }
            Data=next;Selected=id;CommitEdit();Feedback(Validation.ok);return true;
        }
        public void RemoveSelectedExtra()
        {
            if(Selected<5)return;
            Data.RemoveExtra(Selected);
            Selected=Data.ExtraCount==0?0:Mathf.Min(Selected,4+Data.ExtraCount);
            CommitEdit();ClickSound();
        }
        public bool SetMonitorArm(bool arm)
        {
            var next=Data.Copy();
            next.monitorArm=arm;
            InsetItem(next,0,float.PositiveInfinity);
            var result=next.Check(0);
            if(result.outside){UI.Toast(result.message);Feedback(false);return false;}
            Data=next;Selected=0;CommitEdit();Feedback(Validation.ok);return true;
        }
        public void Shift(int cm) => Nudge(cm,0);
        public void Nudge(int dx,int dz)
        {
            if(Selected==4)
            {
                var delta=Table.localRotation*new Vector3(dx*.01f,0,dz*.01f);
                if(!MoveDesk(deskOffset+new Vector2(delta.x,delta.z)))
                {
                    UI.Toast(AR.Active?"Для большого сдвига нажмите «Перенести».":"Достигнута граница студии.");
                    Feedback(false);return;
                }
                CommitEdit();ClickSound();return;
            }
            var old=Data.Copy();
            var p=Data.Pose(EditTarget);
            if(!MoveItem(EditTarget,p.x+dx*.01f,p.z+dz*.01f))
            {UI.Toast(AR.Active?"ПК выходит за дальность камеры.":"ПК за пределами студии. Выберите «Разместить ПК».");Feedback(false);return;}
            FinishEdit(old);
        }

        // Use the rotated support, not the overhanging monitor panel, to find the nearest valid centre.
        static void InsetItem(Layout plan,int i,float limit)
        {
            if(i==4 || (i==1 && (plan.pcOnFloor || plan.pcVesa!=0)))return;
            var p=plan.Pose(i);
            float newX,newZ;
            if(i==0 && plan.monitorArm)
            {
                float half=plan.Mm(4,0)*.0005f-.04f;
                newX=Mathf.Clamp(p.x,-half,half);
                newZ=Mathf.Clamp(p.z,Mathf.Max(-plan.Mm(4,1)*.0005f,plan.ArmZ-.60f),plan.ArmZ-.06f);
            }
            else
            {
                float a=i==3?0:p.angle*Mathf.Deg2Rad;
                float c=Mathf.Abs(Mathf.Cos(a)),s=Mathf.Abs(Mathf.Sin(a));
                float w=i==3?200:i==0?240:plan.Mm(i,0);
                float d=i==3?200:plan.Mm(i,1);
                float x=(plan.Mm(4,0)-w*c-d*s)*.0005f,z=(plan.Mm(4,1)-d*c-w*s)*.0005f;
                if(x<0 || z<0)return;
                newX=Mathf.Clamp(p.x,-x,x);newZ=Mathf.Clamp(p.z,-z,z);
            }
            if(new Vector2(newX-p.x,newZ-p.z).sqrMagnitude>limit*limit)return;
            p.x=newX;p.z=newZ;
        }
        public bool ResizeSelected(int w,int d,int h)
        {
            int id=Selected;
            var next=Data.Copy();
            if(!next.SetDimensions(id,w,d,h))
            {
                string message="Для монитора выберите диагональ.";
                for(int axis=0;id>0 && axis<3;axis++)
                {
                    if(axis==2 && id>=2 && id<=4 && h==0)continue;
                    int value=axis==0?w:axis==1?d:h;
                    int min=Layout.MinMm(id,axis),max=Layout.MaxMm(id,axis);
                    if(value>=min && value<=max)continue;
                    string label=axis==0?"Ширина":axis==1?"Глубина":"Высота";
                    message=label+" от "+min+" до "+max+" мм";break;
                }
                UI.Toast(message);Feedback(false);return false;
            }
            var result=next.Check(id);
            bool adjusted=id==4 && result.outside;
            if(adjusted)
            {
                for(int i=0;i<5+next.ExtraCount;i++)InsetItem(next,i,.08f);
                result=next.Check(id);
            }
            if(result.outside)
            {
                UI.Toast(result.message+". Сдвиньте предмет или измените размер.");
                Feedback(false);return false;
            }
            Data=next;CommitEdit();Feedback(Validation.ok);
            if(adjusted)UI.Toast("Предметы у края сдвинуты внутрь столешницы.");
            return true;
        }
        public bool ChangePC(int model, int vesa=0)
        {
            var next=Data.Copy();
            if(!next.SetPcModel(model) || (model==1 && !next.SetVesa(vesa)))return false;
            if(next.pcVesa==0 && !next.pcOnFloor)
            {
                InsetItem(next,1,float.PositiveInfinity);
                if(next.Check(1).outside)
                {
                    next.items[1].angle=next.Mm(1,1)>next.Mm(4,1)?90:0;
                    InsetItem(next,1,float.PositiveInfinity);
                    if(next.Check(1).outside)
                    {
                        UI.Toast("Освободите место на столе для смены ПК.");
                        Feedback(false);return false;
                    }
                }
            }
            Data=next;Selected=1;UI.ClearNotice();CommitEdit();Feedback(Validation.ok);
            if(vesa!=0)
            {
                if(!AR.Active && View!=3)SetView(4);
                UI.Toast("Плата двигается и поворачивается вместе с монитором.");
            }
            return true;
        }

        // Width/depth in Layout are the footprint after the supporting face
        // changes. The model and collider keep their upright local axes.
        public static Quaternion CaseRotation(int face)
        {
            switch(face)
            {
                case 1:return Quaternion.AngleAxis(180,Vector3.forward);
                case 2:return Quaternion.AngleAxis(90,Vector3.forward);
                case 3:return Quaternion.AngleAxis(-90,Vector3.forward);
                case 4:return Quaternion.AngleAxis(-90,Vector3.right);
                case 5:return Quaternion.AngleAxis(90,Vector3.right);
                default:return Quaternion.identity;
            }
        }

        public bool SetCase(int face,bool open)
        {
            if(Data.pcModel==1 || face<0 || face>5)return false;
            if(Data.pcFace==face && Data.pcOpen==open)return true;
            var next=Data.Copy();
            next.pcFace=face;
            next.pcOpen=open;
            // Keep the existing centre and yaw whenever possible. A larger face
            // may have to slide in from an edge, or turn on a shallow desk.
            if(!next.pcOnFloor && face!=Data.pcFace)
            {
                InsetItem(next,1,float.PositiveInfinity);
                if(next.Check(1).outside)
                {
                    next.items[1].angle=next.Mm(1,1)>next.Mm(4,1)?90:0;
                    InsetItem(next,1,float.PositiveInfinity);
                    if(next.Check(1).outside)
                    {
                        UI.Toast("Для этой грани мало места. Поставьте корпус на пол.");
                        Feedback(false);return false;
                    }
                }
            }
            Data=next;Selected=1;UI.ClearNotice();CommitEdit();Feedback(Validation.ok);
            return true;
        }

        public void PlacePC(int mode)
        {
            if(Data.pcModel==1 || mode<0 || mode>4)return;
            var old=Data.Copy();
            Selected=1;
            var pc=Data.items[1];
            Data.pcOnFloor=mode!=0;
            pc.angle=0;pc.z=0;
            float halfDesk=Data.Mm(4,0)*.0005f,halfPC=Data.Mm(1,0)*.0005f;
            if(!Data.pcOnFloor)
            {
                // A deep case on a shallow desk can be set down sideways.
                if(Data.Mm(1,1)>Data.Mm(4,1)){pc.angle=90;halfPC=Data.Mm(1,1)*.0005f;}
                float edge=halfDesk-halfPC;
                foreach(float x in new[]{edge-.03f,-edge+.03f,edge,-edge})
                {
                    pc.x=x;
                    if((Data.Check(1).mask & 2)==0)break;
                }
            }
            else
            {
                // Inner edge of the feet is 460 mm from centre on the 1200 mm model.
                float x=mode<=2?.46f*Data.Mm(4,0)/1200f-halfPC-.04f:halfDesk+halfPC+.05f;
                pc.x=mode==1 || mode==3?-x:x;
            }
            FinishEdit(old);
        }
        public void Turn(float deg)
        {
            var old=Data.Copy();
            if(Selected==4)Data.yaw=Mathf.DeltaAngle(0,Data.yaw+deg);
            else Data.Pose(EditTarget).angle=Mathf.DeltaAngle(0,Data.Pose(EditTarget).angle+deg);
            FinishEdit(old);
        }
        public void SetFinish(int index){Selected=4;Data.finish=Mathf.Clamp(index,0,2);ClickSound();CommitEdit();}
        public void SetView(int index)
        {
            if(index==3 && (AR.Active || Selected!=1))return;
            if(index==4 && (AR.Active || Data.pcVesa==0))return;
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
                if(!studioDirty || drag>=0 || twisting)return;
            }
            camera.cullingMask = View==4 || View==3 ? camera.cullingMask & ~(1<<29) : camera.cullingMask | (1<<29);
            // Isolate the enclosure for inspection even under the desk. Keep
            // the interactive collider on layer 8 and the UI camera unchanged.
            bool inspectCase=View==3 && Data.pcModel!=1;
            camera.cullingMask=inspectCase ? camera.cullingMask & ~(1<<8) : camera.cullingMask | (1<<8);
            if(View==3 || View==4)
            {
                // In the studio only, frame the physical board without scaling it.
                // With a VESA mount the camera looks back towards the user.
                bool back=Data.pcVesa!=0;
                var pc=Items[1];
                var hit=pc.GetComponent<BoxCollider>();
                bool rear=View==4;
                var centre=rear?Items[0].TransformPoint(0,Data.MountedY-.035f,0):pc.TransformPoint(hit.center);
                var rotation=Table.rotation*Quaternion.Euler(0,back?Data.items[0].angle:0,0)
                    *Quaternion.Euler(rear?16:back?12:inspectCase?(Data.pcFace==3?62:22):52,
                                      rear?154:back?166:inspectCase?58:-27,0);
                float diagonal=Mathf.Sqrt(hit.size.x*hit.size.x+hit.size.z*hit.size.z);
                if(inspectCase)diagonal=Vector3.Scale(hit.size,pc.localScale).magnitude;
                float distance=rear?1.12f:diagonal*2.35f;
                camera.transform.SetPositionAndRotation(centre-rotation*Vector3.forward*distance,rotation);
                float spanHeight=rear?Mathf.Max((Data.MountedY*2+.09f)/viewport.height,
                    (Data.Mm(0,0)*.001f+.10f)/(aspect*viewport.width))
                    :diagonal*(inspectCase?1.06f:1.17f)/Mathf.Min(viewport.height,aspect*viewport.width);
                var planeSize=new Vector2(aspect,1f)*(spanHeight*camera.nearClipPlane/distance*zoom);
                var corner=-Vector2.Scale(viewport.center,planeSize);
                camera.projectionMatrix=Matrix4x4.Frustum(corner.x,corner.x+planeSize.x,
                    corner.y,corner.y+planeSize.y,camera.nearClipPlane,camera.farClipPlane);
                studioViewport=viewport;studioAspect=aspect;studioDirty=false;
                return;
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
            var r=Data.Check(Selected);
            if(r.outside){UI.Toast(r.message+". Возврат на место");Data=before;}
            CommitEdit();Feedback(r.ok);
        }

        Transform NewPart(string name)
        {
            var part=new GameObject(name){layer=8}.transform;
            part.SetParent(Table,false);
            return part;
        }
        void RemovePart(ref Transform part)
        {
            part.gameObject.SetActive(false);
            Furniture.Clear(part);
            Destroy(part.gameObject);
            part=null;
        }
        void SetCaseLayer()
        {
            if(Data.pcModel==1)return;
            foreach(var r in Items[1].GetComponentsInChildren<MeshRenderer>(true))
                if(!r.CompareTag("EditorOnly"))r.gameObject.layer=28;
        }

        void SyncModels()
        {
            if(lastPcModel!=Data.pcModel || lastVesa!=Data.pcVesa || lastPcOpen!=Data.pcOpen)
            {
                Furniture.Clear(Items[1]);
                Furniture.BuildPC(Items[1],Data.pcModel,Data.pcVesa,Data.pcOpen);
                lastPcModel=Data.pcModel;lastVesa=Data.pcVesa;lastPcOpen=Data.pcOpen;
                SetCaseLayer();
            }
            if((View==3 && (Selected!=1 || AR.Active)) ||
                (View==4 && (Data.pcVesa==0 || AR.Active)))
            {
                View=0;azimuth=-13f;elevation=23f;radius=2.41f;zoom=1f;Aim();
            }
            if(lastSize!=Data.size || (armRoot!=null)!=Data.monitorArm)
            {
                Furniture.Clear(Items[0]);Furniture.Monitor(Items[0],Data.size,Data.monitorArm);
                if(Data.monitorArm)
                {
                    if(!armRoot)armRoot=NewPart("Monitor arm");
                    Furniture.BuildArm(armRoot,Data.size);
                }
                else if(armRoot)RemovePart(ref armRoot);
                lastSize=Data.size;
            }
            if(armRoot)
            {
                var monitor=Data.items[0];
                armRoot.localPosition=new Vector3(monitor.x,0,0);
                Furniture.PositionArm(armRoot,Data.ArmZ,monitor.z);
            }
            for(int j=0;j<extras.Length;j++)
            {
                if(j>=Data.ExtraCount)
                {
                    if(extras[j])RemovePart(ref extras[j]);
                    outlines[5+j].enabled=false;
                    continue;
                }
                if(!extras[j])
                {
                    var root=extras[j]=NewPart("Custom item "+(j+1));
                    var box=root.gameObject.AddComponent<BoxCollider>();
                    box.size=Vector3.one;
                    box.center=Vector3.up*.5f;
                    Furniture.Custom(root,j);
                }
                int id=5+j;
                extras[j].localScale=new Vector3(Data.Mm(id,0),Data.Mm(id,2),Data.Mm(id,1))*.001f;
            }
        }
        void Apply(bool refresh=true)
        {
            studioDirty=true;
            Validation=Data.Check(Selected);
            SyncModels();
            if(lastFinish!=Data.finish){Furniture.Finish(Desk,Data.finish);lastFinish=Data.finish;}
            Table.localPosition=new Vector3(deskOffset.x,Table.localPosition.y,deskOffset.y);
            Table.localRotation=Quaternion.Euler(0,Data.yaw,0);
            // Scale each model and its own BoxCollider together. Table and the
            // independent footprint lines always stay in real-world metres.
            Desk.localScale=new Vector3(Data.Mm(4,0)/1200f,1,Data.Mm(4,1)/600f);
            Items[1].localScale=Data.pcModel==0
                ? new Vector3(Data.CaseMm(0)/220f,Data.CaseMm(2)/450f,Data.CaseMm(1)/440f) : Vector3.one;
            var pcBox=Items[1].GetComponent<BoxCollider>();
            pcBox.size=Data.pcVesa!=0 ? new Vector3(Data.MountSide,Layout.MountDepth,Data.MountSide)
                : Data.pcModel!=0 ? new Vector3(Data.CaseMm(0),Data.CaseMm(2),Data.CaseMm(1))*.001f
                : new Vector3(.22f,.45f,.44f);
            pcBox.center=Vector3.up*(Data.pcVesa!=0?.005f:pcBox.size.y*.5f);
            outlines[1].widthMultiplier=Data.pcModel!=0?.0015f:.005f;
            Items[2].localScale=new Vector3(Data.Mm(2,0)/440f,1,Data.Mm(2,1)/150f);
            Items[3].localScale=new Vector3(Data.Mm(3,0)/68f,1,Data.Mm(3,1)/115f);
            AR.SetFootprint(Data.Mm(4,0),Data.Mm(4,1));
            UpdatePCVisibility();
            for(int i=0;i<5+Data.ExtraCount;i++)
            {
                if(i==4)continue;
                var item=ItemTransform(i);
                bool mounted=i==1 && Data.pcVesa!=0;
                ItemPose p=mounted?Data.MountedPose():Data.Pose(i);
                float y=mounted?Data.MountedY:i==1 && Data.pcOnFloor?-.75f:0;
                var rot=Quaternion.Euler(0,p.angle,0);
                if(mounted)rot*=Quaternion.AngleAxis(90,Vector3.right)*Quaternion.AngleAxis(180,Vector3.up);
                var pos=new Vector3(p.x,y,p.z);
                if(mounted) pos-=rot*pcBox.center;
                else if(i==1 && Data.pcFace!=0)
                {
                    rot*=CaseRotation(Data.pcFace);
                    pos+=Vector3.up*(Data.Mm(1,2)*.0005f)-rot*Vector3.up*(Data.CaseMm(2)*.0005f);
                }
                item.SetLocalPositionAndRotation(pos,rot);
                bool error=(Validation.mask&(1<<i))!=0;
                block.Clear();
                block.SetFloat("_Conflict",error?1:0);
                // Apply the committed model to the screen in both AR and the studio.
                // Reapplying here also covers undo, loading plans and rebuilding the monitor.
                if(i==0 && Data.pcModel!=0 && desktop && desktopLabels)
                {
                    block.SetFloat("_DesktopModel",Data.pcModel);
                    block.SetTexture("_Desktop",desktop);
                    block.SetTexture("_DesktopLabels",desktopLabels);
                }
                foreach(var r in item.GetComponentsInChildren<MeshRenderer>(true))r.SetPropertyBlock(block);
                var l=outlines[i];
                l.enabled=item.gameObject.activeSelf && (error||Selected==i||Contours);
                l.startColor=l.endColor=error?bad:good;
                if(mounted)
                {
                    l.transform.SetLocalPositionAndRotation(pos+rot*Vector3.up*.016f,rot);
                    Rect(l,Data.MountSide,Data.MountSide);
                    continue;
                }
                if(i==0 && armRoot)
                {
                    foreach(var r in armRoot.GetComponentsInChildren<MeshRenderer>())r.SetPropertyBlock(block);
                    l.transform.SetLocalPositionAndRotation(new Vector3(p.x,.002f,Data.ArmZ),Quaternion.identity);
                    Rect(l,.08f,.06f);
                    continue;
                }
                l.transform.SetLocalPositionAndRotation(new Vector3(p.x,y+.002f,p.z),Quaternion.Euler(0,i==3?0:p.angle,0));
                float w=i==0?.24f:i==3?.20f:Data.Mm(i,0)*.001f;
                float d=i==3?.20f:Data.Mm(i,1)*.001f;
                Rect(l,w,d);
            }
            float width=Data.Mm(0,0)*.001f;
            var boxes=Items[0].GetComponents<BoxCollider>();
            boxes[0].enabled=boxes[1].enabled=!Data.monitorArm;
            boxes[0].size=new Vector3(.24f,.018f,Data.Mm(0,1)*.001f);
            boxes[2].size=new Vector3(width,width*.5625f,.036f);
            boxes[2].center=Vector3.up*(.105f+width*.28125f);
            bool deskError=(Validation.mask & 16)!=0;
            outlines[4].enabled=Selected==4 || deskError;
            outlines[4].transform.localPosition=Vector3.up*.003f;
            outlines[4].startColor=outlines[4].endColor=deskError?bad:good;
            Rect(outlines[4],Data.Mm(4,0)*.001f,Data.Mm(4,1)*.001f);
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
        // A distant AR placement stays in the plan even when the studio cannot show it.
        // All five PC presets remain available through the inspector.
        static bool InStudio(float x,float z) => x*x+z*z<=1.6f*1.6f;
        void UpdatePCVisibility()
        {
            var pc=Data.items[1];
            bool visible=AR.Active || !Data.pcOnFloor || InStudio(pc.x,pc.z);
            if(Items[1].gameObject.activeSelf==visible)return;
            Items[1].gameObject.SetActive(visible);
            outlines[1].enabled=visible && (Selected==1 || Contours || (Validation.mask&2)!=0);
            if(!visible)UI.Toast("ПК за пределами студии. Выберите «Разместить ПК».");
        }
        bool MoveItem(int id,float x,float z)
        {
            if(id==1 && Data.pcOnFloor)
            {
                if(!AR.Active && !InStudio(x,z))return false;
                if(AR.Active)
                {
                    var camera=AR.Current;
                    var point=Table.TransformPoint(x,-.75f,z);
                    if(Vector3.Distance(camera.transform.position,point)>camera.farClipPlane)return false;
                }
            }
            var p=Data.Pose(id);
            p.x=x;p.z=z;return true;
        }
        bool MoveDesk(Vector2 offset)
        {
            // Keep fine adjustment near its AR anchor or within the studio walls.
            float limit=AR.Active?2f:.60f;
            if(offset.sqrMagnitude>limit*limit+.000001f)return false;
            deskOffset=offset;
            return true;
        }
        bool DeskPoint(int id,Vector2 screen,out Vector3 p)
        {
            p=Vector3.zero;
            var ray=AR.Current.ScreenPointToRay(screen);
            var origin=id==1 && Data.pcOnFloor?Table.TransformPoint(0,-.75f,0):
                id==0 && Data.pcVesa!=0 && (View==3 || View==4)?Table.TransformPoint(0,Data.MountedY,0):Table.position;
            if(!new Plane(Table.up,origin).Raycast(ray,out var distance) || distance>AR.Current.farClipPlane)return false;
            var point=ray.GetPoint(distance);
            // The parent stays fixed while the desk itself follows the finger.
            var basis=id==4?Table.parent:Table;
            p=basis?basis.InverseTransformPoint(point):point;
            return true;
        }
        public void PointerDown(Vector2 screen)
        {
            if(!AR.CanEdit || UI.Modal)return;
            if(OverUI(screen)){ignoreUntilRelease=FingerTouch.activeTouches.Count>0;return;}
            var ray=AR.Current.ScreenPointToRay(screen);
            int i=-1;
            if(Physics.Raycast(ray,out var h,AR.Current.farClipPlane,1<<8))
            {
                i=Array.IndexOf(Items,h.transform);
                if(armRoot && h.transform.parent==armRoot)i=0;
                else if(h.transform==Desk)
                {
                    // The PC can be selected in the inspector and dragged under the desktop.
                    bool hitPC=Selected==1 && Data.pcOnFloor && Items[1].GetComponent<BoxCollider>().Raycast(ray,out _,25f);
                    i=hitPC?1:4;
                }
                else if(i<0)
                {
                    int extra=Array.IndexOf(extras,h.transform);
                    if(extra>=0)i=5+extra;
                }
                if(i<0)return;
                Select(i);
            }
            if(i<0&&AR.Active)return;
            if(i==1 && Data.pcVesa!=0)i=0;
            if(i>=0 && !DeskPoint(i,screen,out startHit))return;
            startOffset=deskOffset;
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
            if(!DeskPoint(drag,screen,out var p))return;
            if(drag==4)
            {
                var shift=p-startHit;
                var offset=startOffset+new Vector2(shift.x,shift.z);
                if(!MoveDesk(offset))return;
                TurningDesk|=shift.sqrMagnitude>.000025f;
            }
            else
            {
                var start=snapshot.Pose(drag);
                float x=Mathf.Round((start.x+p.x-startHit.x)*200f)/200f;
                float z=Mathf.Round((start.z+p.z-startHit.z)*200f)/200f;
                if(!MoveItem(drag,x,z))return;
            }
            Apply();
        }
        public void PointerUp(bool cancel=false)
        {
            if(snapshot!=null && (drag>=0||twisting))
            {
                if(cancel){Data=snapshot;deskOffset=startOffset;Apply();}else FinishEdit(snapshot);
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
            if(lastMode!=AR.State)
            {
                lastMode=AR.State;studioDirty=true;PointerUp(true);
                if(placementRoot!=Table.parent){BeginHistory();Apply();}
                else {UpdatePCVisibility();UI.Refresh();}
            }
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
                    if(snapshot==null){snapshot=Data.Copy();startOffset=deskOffset;}
                    twistStart=Selected==4?Data.yaw:Data.Pose(EditTarget).angle;
                    twistOrigin=angle;twisting=true;ClickSound();
                }
                float delta=-Mathf.DeltaAngle(twistOrigin,angle);
                if(Selected==4)
                {
                    Data.yaw=twistStart+delta;
                    TurningDesk|=Mathf.Abs(delta)>1f;
                }
                else Data.Pose(EditTarget).angle=twistStart+delta;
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

