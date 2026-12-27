using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
using UnityEngine.XR.Management;
#if UNITY_ANDROID
using UnityEngine.Android;
#endif

namespace DeskPlanner
{
    // One anchor for the entire table. All item poses stay local to the top.
    public sealed class ArPlacement : MonoBehaviour
    {
        public ARSession session;
        public Camera studioCamera, arCamera;
        public ARPlaneManager planes;
        public ARRaycastManager raycaster;
        public ARAnchorManager anchors;
        public Transform tabletop;
        public GameObject room;
        public enum Phase { Studio, Starting, Scanning, Ready, Placed, Paused }
        public Phase State { get; private set; }
        public bool Active => State != Phase.Studio;
        public bool CanEdit => State == Phase.Studio || State == Phase.Placed;
        public Camera Current => Active && arCamera.gameObject.activeInHierarchy ? arCamera : studioCamera;
        public string Hint { get; private set; }
        public System.Action<string> Notify;
        public System.Action<bool> Signal;
        readonly List<ARRaycastHit> hits = new List<ARRaycastHit>();
        ARPlane floor;
        Pose pose;
        ARAnchor anchor;
        Transform home;
        LineRenderer outline;
        Coroutine opening;
        float started;

        void Awake()
        {
            home=tabletop.parent;
            var target=new GameObject("Floor preview 120 x 60");
            target.transform.SetParent(transform,false);
            outline=target.AddComponent<LineRenderer>();
            outline.useWorldSpace=false;
            outline.loop=true;
            outline.positionCount=4;
            outline.SetPositions(new[]{new Vector3(-.6f,.004f,-.3f),new Vector3(.6f,.004f,-.3f),
                new Vector3(.6f,.004f,.3f),new Vector3(-.6f,.004f,.3f)});
            outline.widthMultiplier=.012f;
            outline.sharedMaterial=new Material(Resources.Load<Shader>("Markers"));
            outline.startColor=outline.endColor=new Color(.18f,1f,.72f);
            outline.enabled=false;
            Hint="";
        }
        void OnDestroy() { if(outline && outline.sharedMaterial) Destroy(outline.sharedMaterial); }

        public void Begin()
        {
            if(Active)return;
#if UNITY_ANDROID && !UNITY_EDITOR
            State=Phase.Starting;
            Hint="Подключаем камеру…";
            opening=StartCoroutine(OpenCamera());
#else
            Notify?.Invoke("Примерка через камеру доступна на Android с ARCore.");
#endif
        }

        IEnumerator OpenCamera()
        {
            yield return null;
            if(XRGeneralSettings.Instance==null || !XRGeneralSettings.Instance.Manager ||
                !XRGeneralSettings.Instance.Manager.activeLoader)
            { Fail("ARCore недоступен. Проверьте сервисы Google Play для AR."); yield break; }
#if UNITY_ANDROID && !UNITY_EDITOR
            if(!Permission.HasUserAuthorizedPermission(Permission.Camera))
            {
                bool answer=false;
                var callbacks=new PermissionCallbacks();
                callbacks.PermissionGranted+=_=>answer=true;
                callbacks.PermissionDenied+=_=>answer=true;
                Permission.RequestUserPermission(Permission.Camera,callbacks);
                float since=Time.realtimeSinceStartup;
                while(!answer && Time.realtimeSinceStartup-since<45f)yield return null;
                if(!Permission.HasUserAuthorizedPermission(Permission.Camera))
                { Fail("Разрешите доступ к камере в настройках Android.");yield break; }
            }
#endif
            if(ARSession.state==ARSessionState.None || ARSession.state==ARSessionState.CheckingAvailability)
                yield return ARSession.CheckAvailability();
            if(ARSession.state==ARSessionState.NeedsInstall)yield return ARSession.Install();
            if(ARSession.state==ARSessionState.Unsupported || ARSession.state==ARSessionState.NeedsInstall)
            { Fail("Нет поддержки ARCore или требуется обновление сервисов AR.");yield break; }
            opening=null;
            room.SetActive(false);
            tabletop.gameObject.SetActive(false);
            studioCamera.gameObject.SetActive(false);
            session.gameObject.SetActive(true);
            planes.gameObject.SetActive(true);
            ResetFloor();
        }
        void Fail(string reason)
        {
            opening=null;
            Leave();
            Notify?.Invoke(reason);
        }
        void ReleaseAnchor()
        {
            tabletop.SetParent(home,false);
            tabletop.localPosition=Vector3.zero;
            if(anchor!=null) Destroy(anchor.gameObject);
            anchor=null;
            floor=null;
            outline.enabled=false;
        }
        public void ResetFloor()
        {
            ReleaseAnchor();
            tabletop.gameObject.SetActive(false);
            State=Phase.Scanning;
            Hint="Направьте центр экрана на свободный участок пола";
            started=Time.unscaledTime;
        }
        public void Leave()
        {
            if(opening!=null)StopCoroutine(opening);
            opening=null;
            ReleaseAnchor();
            planes.gameObject.SetActive(false);
            session.gameObject.SetActive(false);
            studioCamera.gameObject.SetActive(true);
            room.SetActive(true);
            tabletop.gameObject.SetActive(true);
            State=Phase.Studio;
            Hint="";
        }
        public void Confirm()
        {
            if(State!=Phase.Ready || !floor || floor.trackingState!=TrackingState.Tracking ||
                ARSession.state!=ARSessionState.SessionTracking)return;
            anchor=anchors.AttachAnchor(floor,pose);
            if(!anchor) { Notify?.Invoke("Не удалось закрепить стол. Выберите другое место.");return; }
            tabletop.SetParent(anchor.transform,false);
            tabletop.localPosition=Vector3.up*.75f;
            tabletop.gameObject.SetActive(true);
            State=Phase.Placed;
            outline.enabled=false;
            Hint="";
            Signal?.Invoke(true);
        }
        void Update()
        {
            if(!Active||State==Phase.Starting)return;
            if(ARSession.state==ARSessionState.Unsupported){Fail("ARCore не поддерживается.");return;}
            if((State==Phase.Placed || State==Phase.Paused) && !anchor)
            {
                ResetFloor();
                Notify?.Invoke("Привязка потеряна. Выберите место заново.");
            }
            if(ARSession.state!=ARSessionState.SessionTracking ||
               (anchor && anchor.trackingState!=TrackingState.Tracking))
            {
                State=anchor?Phase.Paused:Phase.Scanning;
                outline.enabled=false;
                tabletop.gameObject.SetActive(false);
                Hint=Time.unscaledTime-started>12f ?
                    "Мало ориентиров. Добавьте света и медленно осмотрите пол." :
                    "Поиск ориентиров. Медленно перемещайте телефон.";
                return;
            }
            if(anchor)
            {
                State=Phase.Placed;
                Hint="";
                tabletop.gameObject.SetActive(true);
                return;
            }
            floor=null;
            if(raycaster.Raycast(new Vector2(Screen.width*.5f,Screen.height*.5f),hits,TrackableType.PlaneWithinPolygon))
            {
                foreach(var hit in hits)
                {
                    var p=planes.GetPlane(hit.trackableId);
                    if(!p||p.alignment!=PlaneAlignment.HorizontalUp||p.trackingState!=TrackingState.Tracking)continue;
                    var direction=Vector3.ProjectOnPlane(hit.pose.position-arCamera.transform.position,Vector3.up);
                    if(direction.sqrMagnitude<.01f)continue;
                    floor=p;
                    pose=new Pose(hit.pose.position,Quaternion.LookRotation(direction,Vector3.up));
                    break;
                }
            }
            outline.enabled=floor!=null;
            if(!floor)
            {
                State=Phase.Scanning;
                Hint="Медленно наведите камеру на пол";
                return;
            }
            outline.transform.SetPositionAndRotation(pose.position,pose.rotation);
            if(State!=Phase.Ready)Signal?.Invoke(true);
            State=Phase.Ready;
            Hint="Проверьте контур 120 × 60 см на полу";
        }
    }
}

