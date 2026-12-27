using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DeskPlanner
{
    public sealed partial class PlannerUI
    {
        Button pcModel, pcAttachment, pcDetail;
        Camera detailCamera;
        Transform specimen;
        RenderTexture detailImage;
        float previewYaw, previewPitch;
        int choice;
        const int PreviewLayer = 30;

        // A separate orthographic camera keeps the tabletop, AR session and
        // physical scale unchanged until the user actually chooses a computer.
        void ShowPC()
        {
            Open("Модель ПК",654);
            var variants=new Button[3];
            string[] names={"Корпус","Repka Pi 5","Mini-ITX"};

            var canvasArea=Node(dialog,"3D model",30,164,480,264);
            var surface=canvasArea.gameObject.AddComponent<RawImage>();
            detailImage=new RenderTexture(1200,660,24,RenderTextureFormat.ARGB32);
            detailImage.antiAliasing=SystemInfo.GetRenderTextureSupportedMSAASampleCount(
                new RenderTextureDescriptor(1200,660,RenderTextureFormat.ARGB32,24){msaaSamples=4});
            detailImage.Create();
            surface.texture=detailImage;
            detailCamera=new GameObject("PC inspection").AddComponent<Camera>();
            detailCamera.enabled=false;
            detailCamera.targetTexture=detailImage;
            detailCamera.clearFlags=CameraClearFlags.SolidColor;
            detailCamera.backgroundColor=Hex("E9F1EE");
            detailCamera.cullingMask=1<<PreviewLayer;
            detailCamera.nearClipPlane=.005f;
            detailCamera.farClipPlane=3f;
            detailCamera.orthographic=true;
            detailCamera.aspect=480f/264f;
            detailCamera.allowHDR=false;
            detailCamera.useOcclusionCulling=false;
            specimen=new GameObject("PC sample"){layer=PreviewLayer}.transform;
            specimen.position=new Vector3(0,-60,0);
            var trigger=canvasArea.gameObject.AddComponent<EventTrigger>();
            var rotate=new EventTrigger.Entry{eventID=EventTriggerType.Drag};
            rotate.callback.AddListener(evt=>{
                if(!detailCamera)return;
                Vector2 d=((PointerEventData)evt).delta/canvas.scaleFactor;
                previewYaw-=d.x*.55f;
                previewPitch=Mathf.Clamp(previewPitch-d.y*.45f,-86f,89f);
                DrawPreview();
            });
            trigger.triggers.Add(rotate);
            Label(dialog,"Проведите по модели, чтобы повернуть",30,431,480,32,15,muted,false,TextAnchor.MiddleCenter);
            var name=Label(dialog,"",30,467,258,37,22,ink,true);
            var size=Label(dialog,"",292,467,218,37,17,green,true,TextAnchor.MiddleRight);
            var note=Label(dialog,"",30,505,480,62,17,muted);
            Btn(dialog,"Применить",30,579,480,51,()=>{
                if(choice==app.Data.pcModel || app.ChangePC(choice))CloseModal();
            },true,19);
            for(int i=0;i<names.Length;i++)
            {
                int id=i;
                variants[i]=Btn(dialog,names[i],30+i*164,104,152,48,()=>Preview(id),false,18);
            }
            Preview(app.Data.pcModel);

            void Preview(int id)
            {
                choice=id;
                for(int i=0;i<variants.Length;i++)Choose(variants[i],id==i);
                var plan=app.Data.Copy();
                plan.SetPcModel(id);
                name.text=plan.PcName;
                size.text=(id==2?"≈ ":"")+plan.Mm(1,0)+" × "+plan.Mm(1,1)+" × "+plan.Mm(1,2)+" мм";
                note.text=id==0?"Настройте размеры корпуса и выберите место на столе или на полу.":
                    id==1?"RK3588  ·  GPIO 40 контактов  ·  HDMI\nНа столе или за монитором на VESA 75 / 100.":
                    "Открытый корпус с блоком питания  ·  RK3588\nПлата 170 × 170 мм. Размеры корпуса примерные.";
                Furniture.Clear(specimen);
                specimen.localScale=id==0?new Vector3(plan.Mm(1,0)/220f,plan.Mm(1,2)/450f,plan.Mm(1,1)/440f):Vector3.one;
                Furniture.BuildPC(specimen,id);
                previewPitch=id==0?21:id==1?54:69;
                previewYaw=id==0?-31:id==1?-24:18;
                DrawPreview();
            }
        }

        void DrawPreview()
        {
            var rotation=Quaternion.Euler(previewPitch,previewYaw,0);
            var inv=Quaternion.Inverse(rotation);
            Bounds frame=new Bounds();
            bool first=true;
            foreach(var r in specimen.GetComponentsInChildren<MeshRenderer>())
            {
                if(r.name=="Contact shadow")continue;
                var b=r.bounds;
                var c=inv*(b.center-specimen.position);
                var e=b.extents;
                for(int i=0;i<8;i++)
                {
                    Vector3 corner=c+inv*new Vector3((i&1)==0?e.x:-e.x,(i&2)==0?e.y:-e.y,(i&4)==0?e.z:-e.z);
                    if(first){frame=new Bounds(corner,Vector3.zero);first=false;}
                    else frame.Encapsulate(corner);
                }
            }
            detailCamera.orthographicSize=Mathf.Max(.01f,Mathf.Max(frame.extents.y,
                frame.extents.x/detailCamera.aspect)*1.12f);
            detailCamera.transform.SetPositionAndRotation(specimen.position+
                rotation*(frame.center-Vector3.forward),rotation);
            detailCamera.Render();
        }

        void ReleasePreview()
        {
            if(specimen){Furniture.Clear(specimen);Destroy(specimen.gameObject);specimen=null;}
            if(detailCamera){detailCamera.targetTexture=null;Destroy(detailCamera.gameObject);detailCamera=null;}
            if(detailImage){detailImage.Release();Destroy(detailImage);detailImage=null;}
        }

        void ShowVesa()
        {
            Open("Размещение Repka Pi 5",444);
            Body("На столе плату можно двигать отдельно. За экраном она перемещается и поворачивается вместе с монитором.",99,70);
            var desk=Btn(dialog,"На столе",30,186,480,50,()=>ApplyMount(0),false,18);
            var small=Btn(dialog,"VESA 75",30,248,234,50,()=>ApplyMount(75),false,18);
            var large=Btn(dialog,"VESA 100",276,248,234,50,()=>ApplyMount(100),false,18);
            Choose(desk,app.Data.pcVesa==0);
            Choose(small,app.Data.pcVesa==75);
            Choose(large,app.Data.pcVesa==100);
            Body("Шаг крепления — 75 × 75 или 100 × 100 мм. Переходник показан условно. Проверьте совместимость со стойкой или кронштейном.",309,98);
            void ApplyMount(int mm)
            {
                if(app.ChangePC(1,mm))CloseModal();
            }
        }
    }
}
