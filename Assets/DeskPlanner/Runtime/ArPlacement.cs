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
        int previewWidth, previewDepth;
        string previewHint;
        // Invalidate a pending launch without stopping shared ARSession checks.
        int launchVersion;
        public bool Connecting => State==Phase.Starting && !arCamera.gameObject.activeInHierarchy;
        float started;
        int placementVersion;

        void Awake()
        {
            home=tabletop.parent;
#if UNITY_EDITOR
            // The simulation environment stays loaded between AR sessions.
            // Only its own pass should draw it, never the studio camera.
            studioCamera.cullingMask &= ~LayerMask.GetMask("XR Simulation");
#endif
            anchors.trackablesChanged.AddListener(OnAnchorsChanged);
            var target=new GameObject("Floor preview");
            target.transform.SetParent(transform,false);
            outline=target.AddComponent<LineRenderer>();
            outline.useWorldSpace=false;
            outline.loop=true;
            outline.positionCount=4;
            outline.widthMultiplier=.012f;
            outline.sharedMaterial=new Material(Resources.Load<Shader>("Markers"));
            outline.startColor=outline.endColor=new Color(.18f,1f,.72f);
            outline.enabled=false;
            Hint="";
        }
        public void SetFootprint(int widthMm,int depthMm)
        {
            if(previewWidth==widthMm && previewDepth==depthMm)return;
            previewWidth=widthMm;previewDepth=depthMm;
            float x=widthMm*.0005f,z=depthMm*.0005f;
            outline.SetPosition(0,new Vector3(-x,.004f,-z));
            outline.SetPosition(1,new Vector3( x,.004f,-z));
            outline.SetPosition(2,new Vector3( x,.004f, z));
            outline.SetPosition(3,new Vector3(-x,.004f, z));
            string size=$"{widthMm/10f:0.#} × {depthMm/10f:0.#}".Replace('.',',');
            previewHint="Проверьте контур "+size+" см на полу";
        }
        void OnDestroy()
        {
            placementVersion++;
            if(anchors)anchors.trackablesChanged.RemoveListener(OnAnchorsChanged);
            if(outline && outline.sharedMaterial)Destroy(outline.sharedMaterial);
        }

        void OnAnchorsChanged(ARTrackablesChangedEventArgs<ARAnchor> changes)
        {
            if(!anchor)return;
            foreach(var removed in changes.removed)
            {
                if(removed.Key!=anchor.trackableId)continue;
                // The manager will destroy the old anchor, so detach our content first.
                anchor=null;
                ResetFloor();
                Notify?.Invoke("Привязка потеряна. Выберите место заново.");
                break;
            }
        }

        public void Begin()
        {
            if(Active)return;
#if UNITY_ANDROID || UNITY_EDITOR
#if UNITY_EDITOR
            if (XRGeneralSettings.Instance == null || !XRGeneralSettings.Instance.Manager ||
                !(XRGeneralSettings.Instance.Manager.activeLoader is UnityEngine.XR.Simulation.SimulationLoader))
            {
                Notify?.Invoke("Для проверки на ПК включите XR Simulation.");
                return;
            }
#endif
            State=Phase.Starting;
            room.SetActive(false);
            tabletop.gameObject.SetActive(false);
            Hint="Проверяем поддержку AR…";
            StartCoroutine(OpenCamera(++launchVersion));
#else
            Notify?.Invoke("Примерка через камеру доступна на Android с ARCore.");
#endif
        }

        IEnumerator OpenCamera(int request)
        {
            // Let the first frame show the AR instructions before any system prompts.
            yield return null;
            if(request!=launchVersion)yield break;
            if(XRGeneralSettings.Instance==null || !XRGeneralSettings.Instance.Manager ||
                !XRGeneralSettings.Instance.Manager.activeLoader)
            { Fail("ARCore недоступен. Проверьте сервисы Google Play для AR."); yield break; }
            if(ARSession.state==ARSessionState.None || ARSession.state==ARSessionState.CheckingAvailability)
                yield return ARSession.CheckAvailability();
            if(request!=launchVersion)yield break;
            if(ARSession.state==ARSessionState.NeedsInstall || ARSession.state==ARSessionState.Installing)
            {
                Hint="Проверяем Сервисы Google Play для AR…";
                yield return ARSession.Install();
                if(request!=launchVersion)yield break;
            }
            if(ARSession.state==ARSessionState.Unsupported || ARSession.state==ARSessionState.NeedsInstall)
            { Fail("ARCore недоступен. Открыта 3D-студия.");yield break; }
#if UNITY_ANDROID && !UNITY_EDITOR
            if(!Permission.HasUserAuthorizedPermission(Permission.Camera))
            {
                Hint="Разрешите доступ к камере для примерки.";
                bool answer=false;
                var callbacks=new PermissionCallbacks();
                callbacks.PermissionGranted+=_=>answer=true;
                callbacks.PermissionDenied+=_=>answer=true;
                Permission.RequestUserPermission(Permission.Camera,callbacks);
                float since=Time.realtimeSinceStartup;
                while(!answer && request==launchVersion && Time.realtimeSinceStartup-since<45f)
                    yield return null;
                if(request!=launchVersion)yield break;
                if(!Permission.HasUserAuthorizedPermission(Permission.Camera))
                { Fail("Камера недоступна. Для AR разрешите доступ в настройках Android.");yield break; }
            }
#endif
            studioCamera.gameObject.SetActive(false);
#if UNITY_EDITOR
            // The simulation session discovers an active XR Origin on startup.
            planes.gameObject.SetActive(true);
            session.gameObject.SetActive(true);
#else
            session.gameObject.SetActive(true);
            planes.gameObject.SetActive(true);
#endif
            ResetFloor();
        }
        void Fail(string reason)
        {
            Leave();
            Notify?.Invoke(reason);
        }
        void ReleaseAnchor()
        {
            placementVersion++;
            tabletop.SetParent(home,false);
            tabletop.localPosition=Vector3.zero;
            var previous=anchor;
            anchor=null;
            if(previous)
            {
                if(!anchors.isActiveAndEnabled || !anchors.TryRemoveAnchor(previous))
                    Destroy(previous.gameObject);
            }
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
            ++launchVersion;
            ReleaseAnchor();
            planes.gameObject.SetActive(false);
            session.gameObject.SetActive(false);
            studioCamera.gameObject.SetActive(true);
            room.SetActive(true);
            tabletop.gameObject.SetActive(true);
            State=Phase.Studio;
            Hint="";
        }
        public async void Confirm()
        {
            if(State!=Phase.Ready || !floor || floor.trackingState!=TrackingState.Tracking ||
                ARSession.state!=ARSessionState.SessionTracking)return;
            // Keep a world anchor at the hit pose even if the plane is later merged or removed.
            int version=++placementVersion;
            State=Phase.Starting;
            Hint="Закрепляем стол…";
            outline.enabled=false;
            ARAnchor created=null;
            try
            {
                var result=await anchors.TryAddAnchorAsync(pose);
                if(result.status.IsSuccess())created=result.value;
            }
            catch(System.Exception e)
            {
                Debug.LogWarning("DeskPlanner: anchor unavailable. "+e.Message);
            }
            if(!this || version!=placementVersion)
            {
                if(created)Destroy(created.gameObject);
                return;
            }
            if(!created)
            {
                ResetFloor();
                Notify?.Invoke("Не удалось закрепить стол. Выберите другое место.");
                return;
            }
            anchor=created;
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
            var center=new Vector2(Screen.width*.5f,Screen.height*.5f);
#if UNITY_EDITOR
            if(arCamera.targetTexture) center=arCamera.pixelRect.center;
#endif
            if(raycaster.Raycast(center,hits,TrackableType.PlaneWithinPolygon))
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
            // Confirm keeps the tabletop's local yaw when parenting it to the anchor.
            outline.transform.SetPositionAndRotation(pose.position,pose.rotation*tabletop.localRotation);
            if(State!=Phase.Ready)Signal?.Invoke(true);
            State=Phase.Ready;
            Hint=previewHint;
        }
    }
}

