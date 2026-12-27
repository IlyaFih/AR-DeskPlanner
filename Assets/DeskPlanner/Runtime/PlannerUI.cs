using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace DeskPlanner
{
    // All coordinates are in canvas units, measured from the top left.
    public sealed class PlannerUI : MonoBehaviour
    {
        Planner app;
        Canvas canvas;
        Font font;
        Sprite rounded;
        RectTransform root, bar, studio, leave, tools, views, scan, target, arActions, actions;
        RectTransform sheet, dialog, notice, bubble, shift, sizes, rotation, welcome, disclosure;
        RectTransform tabs, status, material, divider, materialLine, toolLabel, collapse, reopen;
        Text title, spec, clearance, angle, finish, hint, tip, fps, toast, editingHint, deskHint;
        Button contours, place, save, arSave, help;
        readonly Button[] objects = new Button[5], inches = new Button[3],
                          finishes = new Button[3], viewsList = new Button[3];
        readonly string[] labels = { "Монитор", "Системный блок", "Клавиатура", "Мышь", "Стол" };
        readonly string[] specs = { "", "22 x 44 см", "44 x 15 см", "6,8 x 11,5 см", "120 x 60 см" };
        readonly string[] wood = { "Дуб", "Орех", "Иней" };
        readonly int[] screens = { 24, 27, 32 };
        readonly Color ink = Hex("123D3C"), green = Hex("06675D"), mint = Hex("CDF3DF"),
            muted = Hex("526E6A"), line = Hex("DAE5DF"), milk = Hex("FFFEFA"),
            bad = Hex("A93023"), white = Color.white;
        InputField field;
        float hideAt, width, height, left, right, top, bottom;
        bool showFps, folded;
        int lastFps = -1;

        public bool Modal { get { return sheet && sheet.gameObject.activeSelf; } }

        static Color Hex(string hex)
        {
            Color c;
            ColorUtility.TryParseHtmlString("#" + hex, out c);
            return c;
        }

        static Sprite Corner()
        {
            const int n = 64;
            Texture2D texture = new Texture2D(n, n, TextureFormat.RGBA32, false);
            texture.wrapMode = TextureWrapMode.Clamp;
            for (int x = 0; x < n; x++)
            for (int y = 0; y < n; y++)
            {
                float a = Mathf.Max(0, Mathf.Abs(x - 31.5f) - 8);
                float b = Mathf.Max(0, Mathf.Abs(y - 31.5f) - 8);
                texture.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(24 - Mathf.Sqrt(a*a + b*b))));
            }
            texture.Apply(false, true);
            return Sprite.Create(texture, new Rect(0,0,n,n), Vector2.one * .5f, 100, 0,
                                 SpriteMeshType.FullRect, new Vector4(24,24,24,24));
        }

        void OnDestroy()
        {
            if (rounded) { Destroy(rounded.texture); Destroy(rounded); }
            if (canvas) Destroy(canvas.gameObject);
        }

        static void Set(RectTransform r, float x, float y, float w, float h)
        {
            r.anchoredPosition = new Vector2(x, -y);
            r.sizeDelta = new Vector2(w, h);
        }
        static void Visible(Component c, bool show)
        {
            if (c.gameObject.activeSelf != show) c.gameObject.SetActive(show);
        }
        RectTransform Node(Transform parent, string name, float x, float y, float w, float h)
        {
            var r = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            r.SetParent(parent, false);
            r.pivot = r.anchorMin = r.anchorMax = Vector2.up;
            Set(r, x, y, w, h);
            return r;
        }
        RectTransform Box(Transform p, string name, float x, float y, float w, float h,
                          Color color, float radius = 10, bool capture = false)
        {
            var r = Node(p, name, x,y,w,h);
            var im = r.gameObject.AddComponent<Image>();
            im.color = color;
            im.raycastTarget = capture;
            if (radius > 0)
            {
                im.sprite = rounded;
                im.type = Image.Type.Sliced;
                im.pixelsPerUnitMultiplier = 24f / radius;
            }
            return r;
        }
        RectTransform Card(Transform p, string name, float x, float y, float w, float h)
        {
            var r = Box(p, name, x,y,w,h, milk,16,true);
            var shadow = r.gameObject.AddComponent<Shadow>();
            shadow.effectDistance = new Vector2(0,-4);
            shadow.effectColor = new Color(.03f,.12f,.1f,.10f);
            return r;
        }
        Text Label(Transform p, string s, float x, float y, float w, float h, int pt,
                   Color color, bool bold = false, TextAnchor align = TextAnchor.MiddleLeft)
        {
            var t = Node(p, "Text", x,y,w,h).gameObject.AddComponent<Text>();
            t.font = font;
            t.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            t.fontSize = pt;
            t.color = color;
            t.alignment = align;
            t.raycastTarget = false;
            t.supportRichText = false;
            t.resizeTextForBestFit = true;
            t.resizeTextMinSize = Mathf.Min(12, pt);
            t.resizeTextMaxSize = pt;
            t.text = s;
            return t;
        }
        Button Btn(Transform p, string s, float x, float y, float w, float h,
                   Action action, bool main = false, int pt = 16)
        {
            var r = Box(p, s, x,y,w,h, main ? green : milk,10,true);
            var button = r.gameObject.AddComponent<Button>();
            button.targetGraphic = r.GetComponent<Image>();
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            Label(r,s,4,0,w-8,h,pt,main ? white : ink,true,TextAnchor.MiddleCenter);
            // Planner already plays a success or warning sound for edits.
            button.onClick.AddListener(() => action());
            return button;
        }
        void Choose(Button b, bool selected)
        {
            b.image.color = selected ? green : Hex("EDF4EF");
            b.GetComponentInChildren<Text>(true).color = selected ? white : ink;
        }
        void Stroke(Transform p, float x, float y, float w, float h, Color c)
        {
            Box(p,"Line",x,y,w,h,c,0);
        }

        // Small pictograms use plain geometry, independent of OS symbol fonts.
        void Icon(Transform p, int id)
        {
            Transform g = Node(p,"Icon",15,10,26,26);
            float x = id == 1 || id == 3 ? 5 : 1;
            float y = id == 2 ? 6 : id == 4 ? 7 : id == 0 ? 3 : 1;
            float w = 26 - x * 2, h = id == 4 ? 5 : id == 0 ? 16 : 26 - y * 2;
            float radius = id == 3 ? 8 : 3;
            Box(g,"Outline",x,y,w,h,ink,radius);
            Box(g,"Inside",x+2,y+2,w-4,h-4,milk,Mathf.Max(0,radius-2));
            if (id == 0) { Stroke(g,12,19,2,4,ink); Stroke(g,7,23,12,2,ink); }
            if (id == 1) { Stroke(g,9,6,8,2,ink); Box(g,"Fan",9,12,8,8,ink,4); }
            if (id == 2) { for (int i=0;i<5;i++) Stroke(g,4+4*i,10,2,2,ink); Stroke(g,7,15,12,2,ink); }
            if (id == 3) { Stroke(g,6,11,14,2,ink); Stroke(g,12,3,2,9,ink); }
            if (id == 4) { Stroke(g,3,12,2,11,ink); Stroke(g,21,12,2,11,ink); }
        }

        public void Init(Planner app)
        {
            this.app = app;
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            rounded = Corner();
#if UNITY_ANDROID && !UNITY_EDITOR
            var uiShader=Graphic.defaultGraphicMaterial.shader;
            Debug.Log($"DeskPlanner: Canvas={uiShader.name} supported={uiShader.isSupported}, font={font.name}");
#endif
            if (!EventSystem.current)
                new GameObject("Desk input", typeof(EventSystem), typeof(InputSystemUIInputModule));
            var go = new GameObject("DeskPlanner UI",typeof(RectTransform),typeof(Canvas),
                                    typeof(CanvasScaler),typeof(GraphicRaycaster));
            root = Node(go.transform,"Screen",0,0,1280,720);
            canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            // Layout and pointer coordinates share one scale, even while rotating.
            go.GetComponent<CanvasScaler>().enabled = false;
            BuildBar();
            bubble = Box(root,"Selection",0,0,180,40,ink,11);
            tip = Label(bubble,"",8,0,164,40,16,white,true,TextAnchor.MiddleCenter);
            BuildTools();
            BuildViews();
            sheet = Box(root,"Modal",0,0,1280,720,new Color(.04f,.14f,.15f,.45f),0,true);
            notice = Box(root,"Notice",0,0,550,51,ink);
            toast = Label(notice,"",12,0,526,51,17,white,true,TextAnchor.MiddleCenter);
            Visible(notice,false);
            Visible(sheet,false);
            Refresh();
            LateUpdate();

        }

        void BuildBar()
        {
            bar = Card(root,"Navigation",26,24,1228,64);
            var logo = Box(bar,"Desk",12,11,42,42,ink,12);
            Stroke(logo,8,21,26,3,mint);
            Stroke(logo,10,24,3,8,white); Stroke(logo,29,24,3,8,white);
            Box(logo,"Screen",13,9,16,10,white,2); Stroke(logo,20,16,2,6,white);
            Label(bar,"DeskPlanner",65,0,150,64,23,ink,true);
            studio = Node(bar,"Studio",210,0,150,64);
            Stroke(studio,0,21,1,22,line);
            Label(studio,"3D-СТУДИЯ",16,0,128,64,14,muted,true);
            actions = Node(studio,"Actions",0,0,480,64);
            Btn(actions,"Сбросить",0,9,113,46,ShowReset);
            Btn(actions,"Открыть",117,9,105,46,ShowLoad);
            save = Btn(actions,"Сохранить",230,9,119,46,ShowSave,true);
            Btn(actions,"В комнату",356,9,124,46,ShowAR,true);
            leave = Node(bar,"AR",340,0,144,64);
            Btn(leave,"3D-студия",0,9,140,46,app.AR.Leave).image.color=mint;
            var meter = Btn(bar,"FPS",0,10,83,44,() => { app.ClickSound(); showFps=!showFps; lastFps=-1; },false,14);
            fps = meter.GetComponentInChildren<Text>();
            fps.color = muted;
            help = Btn(bar,"?",0,10,44,44,ShowHelp,false,21);
            help.image.color = Hex("EDF4EF");
        }

        void BuildTools()
        {
            tools = Card(root,"Inspector",925,116,334,522);
            toolLabel=Label(tools,"РАБОЧЕЕ МЕСТО",20,15,178,25,14,green,true).rectTransform;
            collapse=(RectTransform)Btn(tools,"Скрыть",208,5,106,42,ToggleTools,false,15).transform;
            collapse.GetComponent<Image>().color=Hex("EDF4EF");
            reopen=(RectTransform)Btn(root,"Настроить",0,0,158,56,ToggleTools,true,18).transform;
            tabs=Node(tools,"Objects",20,52,294,46);
            for(int i=0;i<5;i++)
            {
                int id=i;
                objects[i]=Btn(tabs,"",60*i,0,55,46,() => app.Select(id));
                objects[i].name=labels[i];
                Icon(objects[i].transform,i);
            }
            divider=Box(tools,"Divider",20,105,294,1,line,0);
            title=Label(tools,"",20,114,188,38,23,ink,true);
            spec=Label(tools,"",206,114,108,38,15,muted,false,TextAnchor.MiddleRight);
            sizes=Node(tools,"Sizes",20,159,294,46);
            shift=Node(tools,"Shift",20,275,294,46);
            editingHint=Label(tools,"",20,155,294,54,16,muted);
            deskHint=Label(tools,"Поворот всего стола",20,275,294,46,16,ink,true);
            rotation=Node(tools,"Rotation",20,331,294,46);
            for(int i=0;i<3;i++)
            {
                int index=i;
                inches[i]=Btn(sizes,screens[i]+"\"",100*i,0,94,46,() => app.SetSize(screens[index]),false,20);
                int step=i==0 ? -1 : i==1 ? 1 : -4;
                var b=Btn(shift,(step>0?"+":"")+step+" см",100*i,0,94,46,() => app.Shift(step));
                b.image.color=i==2?mint:Hex("EDF4EF");
            }
            status=Box(tools,"Clearance",20,216,294,49,mint);
            clearance=Label(status,"",12,0,270,49,16,green,true);
            Btn(rotation,"-5°",0,0,94,46,() => app.Turn(-5)).image.color=Hex("EDF4EF");
            angle=Label(rotation,"",98,0,98,46,16,muted,false,TextAnchor.MiddleCenter);
            Btn(rotation,"+5°",200,0,94,46,() => app.Turn(5)).image.color=Hex("EDF4EF");
            materialLine=Box(tools,"Finish divider",20,391,294,1,line,0);
            material=Node(tools,"Finish",20,401,294,97);
            Label(material,"Столешница",0,0,165,35,17,ink,true);
            finish=Label(material,"",165,0,129,35,16,muted,false,TextAnchor.MiddleRight);
            Color[] colors={Hex("DFAE77"),Hex("83553D"),Hex("CEDBD7")};
            for(int i=0;i<3;i++)
            {
                int index=i;
                var b=finishes[i]=Btn(material,wood[i],i*100,49,94,48,() => app.SetFinish(index));
                Set(b.GetComponentInChildren<Text>().rectTransform,24,0,66,48);
                Box(b.transform,"Sample",9,16,16,16,colors[i],8);
            }
            arActions=Node(tools,"AR tools",14,512,306,46);
            Btn(arActions,"Перенести",0,0,104,46,() => app.AR.ResetFloor(),false,15);
            Btn(arActions,"Открыть",106,0,90,46,ShowLoad,false,15);
            arSave=Btn(arActions,"Сохранить",198,0,108,46,ShowSave,true,15);
        }

        void BuildViews()
        {
            views=Card(root,"Views",26,636,408,60);
            string[] names={"Спереди","Сбоку","Сверху"};
            for(int i=0;i<3;i++)
            {
                int id=i;
                viewsList[i]=Btn(views,names[i],7+i*96,7,92,46,() => app.SetView(id));
            }
            contours=Btn(views,"Контуры",295,7,106,46,app.ToggleContours);
            target=Box(root,"Floor target",0,0,12,12,white,6);
            target.gameObject.AddComponent<Outline>().effectColor=ink;
            welcome=Card(root,"AR welcome",0,243,568,206);
            Label(welcome,"ПРИМЕРКА В AR",30,24,500,24,15,green,true);
            Label(welcome,"Где поставить стол?",30,56,510,45,31,ink,true);
            Label(welcome,"Освободите место 120 × 60 см. Направьте камеру на пол и медленно поверните телефон, пока не появится зелёный контур.",30,108,508,76,19,ink);
            scan=Card(root,"Floor placement",0,610,720,70);
            hint=Label(scan,"",17,0,510,70,17,ink,true);
            place=Btn(scan,"Поставить стол",536,10,174,50,() => app.AR.Confirm(),true);
            // Non-modal disclosure stays available while choosing a spot.
            disclosure=Node(scan,"ARCore notice",0,66,720,56);
            Stroke(disclosure,17,0,686,1,line);
            Label(disclosure,"Приложение использует Сервисы Google Play для AR (ARCore), которые предоставляет Google.",17,4,386,48,14,muted);
            var privacy=Btn(disclosure,"Политика конфиденциальности Google",418,6,290,44,OpenPrivacy,false,14);
            privacy.image.color=Hex("EDF4EF");
            privacy.GetComponentInChildren<Text>().color=green;
        }

        public void Refresh()
        {
            if (!root) return;
            Layout data=app.Data;
            Result result=app.Validation;
            int id=app.Selected;
            for(int i=0;i<5;i++) objects[i].image.color=i==id?mint:milk;
            for(int i=0;i<3;i++)
            {
                Choose(inches[i],screens[i]==data.size);
                Choose(finishes[i],i==data.finish);
                Choose(viewsList[i],i==app.View);
            }
            Choose(contours,app.Contours);
            specs[0]=(data.size==24?"55":data.size==27?"62":"73")+" см";
            title.text=labels[id];
            spec.text=specs[id];
            finish.text=wood[data.finish];
            Visible(sizes,id==0);
            Visible(shift,id!=4);
            Visible(editingHint,id!=0);
            Visible(deskHint,id==4);
            editingHint.text=id==3?"Оставьте свободный квадрат 20 x 20 см для движения мыши.":
                id==4?"Измените угол стола и выберите отделку столешницы.":
                "Перетащите предмет по столу или выберите шаг сдвига.";
            angle.text=Mathf.RoundToInt(Mathf.DeltaAngle(0,id==4?data.yaw:data.items[id].angle))+"°";
            clearance.text=result.message;
            clearance.color=result.ok?green:white;
            clearance.transform.parent.GetComponent<Image>().color=result.ok?Hex("E2F5EA"):bad;
            string gap=result.gap.ToString("0.#",CultureInfo.InvariantCulture).Replace('.',',');
            tip.text=!result.ok?result.message:id==0?data.size+"\"   "+gap+" см до ПК":
                     id==3?"Зона мыши   20 x 20 см":labels[id]+"   "+specs[id];
            bubble.GetComponent<Image>().color=result.ok?ink:bad;
            save.interactable=arSave.interactable=result.ok;
        }

        public void Toast(string message)
        {
            toast.text=message;
            hideAt=Time.unscaledTime+2.6f;
            Visible(notice,true);
        }

        void ToggleTools()
        {
            folded=!folded;
            app.ClickSound();
        }

        // All controls stay in the display's safe area. The camera target, unlike
        // the controls, must coincide with the centre of the actual raycast.
        bool Measure(out float unitsPerPixel)
        {
            var output=app.AR.Current.targetTexture;
            var bounds=output?new Rect(0,0,output.width,output.height):new Rect(0,0,Screen.width,Screen.height);
            var safe=output?bounds:Screen.safeArea;
            if(safe.width<1 || safe.height<1 || safe.xMax>bounds.width || safe.yMax>bounds.height) safe=bounds;
            bool stacked=safe.width<safe.height*1.12f;
            float scale=stacked?Mathf.Min(safe.width/668f,safe.height/882f):
                                Mathf.Min(safe.width/1060f,safe.height/720f);
            scale=Mathf.Max(.01f,scale);
            if(!Mathf.Approximately(canvas.scaleFactor,scale))canvas.scaleFactor=scale;
            unitsPerPixel=1f/scale;
            width=bounds.width/scale;
            height=bounds.height/scale;
            float padding=stacked?16:22;
            left=safe.xMin/scale+padding;
            right=safe.xMax/scale-padding;
            top=(bounds.height-safe.yMax)/scale+padding;
            bottom=(bounds.height-safe.yMin)/scale-padding;
            return stacked;
        }

        void LayoutHeader(bool active,bool stacked)
        {
            float w=active && !stacked?494:right-left;
            bool twoRows=stacked && !active;
            Set(bar,left,top,w,twoRows?122:64);
            // The action row is a child of the studio label at x=210.
            Set(actions,twoRows?(w-480)*.5f-210:w-702,twoRows?58:0,480,64);
            float helpX=w-(active?204:twoRows?55:546);
            Set((RectTransform)fps.transform.parent,helpX-83,10,83,44);
            Set((RectTransform)help.transform,helpX,10,44,44);
            Set(leave,w-154,0,144,64);
            Visible(studio,!active);
            Visible(leave,active);
        }

        void LayoutTools(bool active,bool stacked)
        {
            // Fixed docking, independent of the desk pose, camera and selection.
            float w=stacked?636:334, h=stacked?298:active?572:522;
            float x=stacked?(left+right-w)*.5f:right-w;
            float y=stacked?bottom-h:active?(top+bottom-h)*.5f:top+94;
            Set(tools,x,y,w,h);
            Set(reopen,right-158,bottom-56,158,56);
            Visible(arActions,active);
            Visible(divider,!stacked);
            Visible(materialLine,!stacked);
            Set(toolLabel,stacked?326:20,stacked?24:15,178,25);
            Set(collapse,stacked?514:208,stacked?14:6,106,42);
            Set(tabs,stacked?16:20,stacked?14:52,294,46);
            float col=stacked?16:20, other=stacked?326:20;
            float row=stacked?(active?70:82):114;
            Set(title.rectTransform,col,row,188,38);
            Set(spec.rectTransform,col+186,row,108,38);
            Set(sizes,col,row+45,294,46);
            Set(editingHint.rectTransform,col,row+41,294,54);
            Set(status,col,stacked?(active?174:216):216,294,49);
            Set(shift,other,stacked?70:275,294,46);
            Set(deskHint.rectTransform,other,stacked?70:275,294,46);
            Set(rotation,other,stacked?126:331,294,46);
            Set(material,other,stacked?185:401,294,97);
            Set(arActions,stacked?10:14,stacked?235:512,306,46);
            if(!active)
            {
                float viewsY=stacked && !folded?y-70:bottom-60;
                Set(views,stacked && !folded?(left+right-408)*.5f:left,viewsY,408,60);
                float edge=stacked || folded?right:x-12;
                float start=top+bar.sizeDelta.y+8;
                var viewport=Rect.MinMaxRect(left/width,1f-(viewsY-8)/height,edge/width,1f-start/height);
                app.FitStudio(viewport);
            }
        }

        void LayoutScan(ArPlacement ar)
        {
            bool connecting=ar.Connecting;
            bool info=connecting || ar.State==ArPlacement.Phase.Scanning || ar.State==ArPlacement.Phase.Ready;
            float mid=(left+right)*.5f;
            float factor=Mathf.Min(1,(right-left)/720);
            float h=info?126:70;
            float y=bottom-h*factor;
            scan.localScale=Vector3.one*factor;
            Set(scan,mid-360*factor,y,720,h);
            Set(welcome,mid-284,(top+64+y-206)*.5f,568,206);
            Visible(welcome,connecting);
            Visible(disclosure,info);
            Visible(place,!connecting);
            Set(hint.rectTransform,17,0,connecting?686:510,70);
            hint.alignment=connecting?TextAnchor.MiddleCenter:TextAnchor.MiddleLeft;
            Set(target,width/2-6,height/2-6,12,12);
            place.interactable=ar.State==ArPlacement.Phase.Ready;
            hint.text=ar.Hint;
        }

        void LateUpdate()
        {
            if (!root) return;
            bool stacked=Measure(out float k);
            var ar=app.AR;
            bool active=ar.Active, editing=ar.CanEdit;
            LayoutHeader(active,stacked);
            bool turning=active && editing && app.TurningDesk;
            Visible(bar,!active || !editing || (!turning && !folded));
            Visible(views,!active);
            Visible(tools,editing && !folded && !turning);
            Visible(reopen,editing && folded && !turning);
            Visible(scan,!editing);
            Visible(target,!editing && ar.State!=ArPlacement.Phase.Starting && ar.State!=ArPlacement.Phase.Paused);
            if(!editing)LayoutScan(ar);
            else
            {
                Visible(welcome,false);
                LayoutTools(active,stacked);
            }
            float offsetX=0,offsetY=0;
#if UNITY_EDITOR
            // Off-screen recordings render the UI with the studio camera.
            // Compensate for its off-centre frustum; Android uses an overlay.
            if(canvas.renderMode==RenderMode.ScreenSpaceCamera && canvas.worldCamera==ar.studioCamera)
            {
                var matrix=ar.studioCamera.projectionMatrix;
                offsetX=matrix.m02*width*.5f;
                offsetY=-matrix.m12*height*.5f;
            }
#endif
            Set(root,offsetX,offsetY,width,height);
            int count=showFps?app.Fps:0;
            if(lastFps!=count) { fps.text=showFps?count+" FPS":"FPS"; lastFps=count; }
            Set(sheet,0,0,width,height);
            if(dialog) Set(dialog,(left+right-dialog.sizeDelta.x)/2,(top+bottom-dialog.sizeDelta.y)/2,
                           dialog.sizeDelta.x,dialog.sizeDelta.y);
            if(Time.unscaledTime>hideAt) Visible(notice,false);
            float noticeX=(left+right-550)*.5f;
            if(!Modal && editing && !folded && !stacked)noticeX=(left+right-346-550)*.5f;
            Set(notice,noticeX,Modal?bottom-53:top+bar.sizeDelta.y+12,550,51);
            // The AR inspector already describes the selection. Keep the world
            // unobstructed, including after the inspector has been folded.
            if(active || folded || stacked || Modal || notice.gameObject.activeSelf)
            { Visible(bubble,false); return; }
            int id=app.Selected;
            float lift=id==0?.105f+(app.Data.size==24?.55f:app.Data.size==27?.62f:.73f)*.5625f:
                       id==1?.45f:id==4?.02f:.045f;
            Transform item=id==4?app.Table:app.Items[id];
            Vector3 pt=ar.Current.WorldToScreenPoint(item.TransformPoint(0,lift,0));
            bool inFrame=pt.z>0 && pt.x*k>left && pt.x*k<right-334 && pt.y*k>0 && pt.y*k<height;
            Visible(bubble,inFrame);
            if(!inFrame)return;
            float w=Mathf.Clamp(tip.preferredWidth+28,150,410);
            float x=Mathf.Clamp(pt.x*k-w*.5f,left,right-346-w);
            float y=Mathf.Clamp(height-pt.y*k-54,top+74,bottom-110);
            Set(bubble,x,y,w,42);
            Set(tip.rectTransform,10,0,w-20,42);
        }

        public void CloseModal()
        {
            if (field) field.DeactivateInputField();
            field=null;
            Visible(sheet,false);
            if(dialog) { Visible(dialog,false); Destroy(dialog.gameObject); dialog=null; }

        }
        void Open(string text, float h)
        {
            app.ClickSound();
            if(Modal) CloseModal();
            Visible(sheet,true);
            dialog=Card(sheet,"Dialog",(left+right-540)/2,(top+bottom-h)/2,540,h);
            Label(dialog,"DESKPLANNER",30,22,280,25,14,green,true);
            Label(dialog,text,30,51,472,47,28,ink,true);
            Btn(dialog,"X",474,13,48,43,CloseModal,false,18).image.color=Hex("EFF4F0");
        }
        void Body(string text,float y,float h)
        {
            var t=Label(dialog,text,30,y,480,h,17,ink);
            t.lineSpacing=1.16f;
        }
        static void OpenPrivacy() => Application.OpenURL("https://policies.google.com/privacy");
        void Privacy(float y)
        {
            Body("Для работы AR приложение использует Сервисы Google Play для AR (ARCore). Их предоставляет Google в соответствии со своей политикой конфиденциальности.",y,68);
            var link=Btn(dialog,"Политика конфиденциальности Google",29,y+70,480,42,
                         OpenPrivacy);
            link.GetComponentInChildren<Text>().color=green;
            link.image.color=Hex("EDF4EF");
        }
        public void ShowHelp()
        {
            if (app.AR.Active)
            {
                Open("Примерка в комнате",498);
                Body("1. Наведите камеру на свободный участок пола. Медленно перемещайте телефон и следите за препятствиями.",104,63);
                Body("2. Проверьте зелёный контур 120 × 60 см. Нажмите «Поставить стол». Для смены места нажмите «Перенести».",172,64);
                Body("3. Нажмите «Скрыть» для обзора и «Настроить» для правки. Режим без камеры доступен в «3D-студии».",240,58);
                Privacy(305);
                Btn(dialog,"Продолжить",30,429,480,51,CloseModal,true,18);
                return;
            }
            Open("Поместится ли монитор 32\"?",536);
            Body("1. Сравните три размера монитора. Красная метка покажет, где экран задевает корпус ПК.",105,55);
            Body("2. Перетяните предмет по столу или сдвиньте кнопками. Поверните его двумя пальцами либо кнопками угла.",165,65);
            Body("3. Оставьте для мыши 20 x 20 см. Выберите отделку и сохраните план. Для обзора потяните за фон.",235,65);
            Privacy(313);
            Btn(dialog,"К столу",30,455,480,53,CloseModal,true,18);
        }
        void ShowAR()
        {
            Open("Примерка в комнате",409);
            Body("Освободите место. Медленно наведите камеру на пол. Проверьте зелёный контур стола и следите за препятствиями вокруг.",105,79);
            Privacy(192);
            Btn(dialog,"Запустить AR",30,328,480,53,() => { CloseModal(); app.AR.Begin(); },true);
        }
        public void ShowReset()
        {
            Open("Вернуть исходный комплект?",270);
            Body("Несохранённые изменения пропадут. Ранее сохранённые планы останутся на устройстве.",105,57);
            Btn(dialog,"Отмена",30,188,157,52,CloseModal);
            Btn(dialog,"Сбросить",195,188,315,52,() => { CloseModal(); app.ResetPlan(); },true);
        }
        public void ShowSave()
        {
            Open("Сохранить расстановку",350);
            Body("План останется на этом устройстве. После нового запуска AR выберите место на полу заново.",104,60);
            var border=Box(dialog,"Plan name",30,181,480,57,green,10,true);
            var input=Box(border,"Input",2,2,476,53,white,9,true);
            var text=Label(input,"",13,0,450,53,19,ink);
            text.resizeTextForBestFit=false;
            text.horizontalOverflow=HorizontalWrapMode.Overflow;
            var placeholder=Label(input,"Название плана",13,0,450,53,18,muted);
            field=input.gameObject.AddComponent<InputField>();
            field.targetGraphic=input.GetComponent<Image>();
            field.textComponent=text;
            field.placeholder=placeholder;
            field.characterLimit=32;
            field.lineType=InputField.LineType.SingleLine;
            Btn(dialog,"Отмена",30,268,157,52,CloseModal);
            Btn(dialog,"Сохранить",195,268,315,52,() => { if(app.Save(field.text)) CloseModal(); },true);
        }
        public void SetSaveName(string name) { if(field) field.text=name; }
        public void ShowLoad() { LoadPage(0); }
        void LoadPage(int page)
        {
            var names=app.Names;
            int n=names.Count;
            int count=Mathf.Min(6,n-page*6);
            Open("Мои расстановки",n==0?246:157+count*59+(n>6?59:0));
            if(n==0) Body("Пока нет сохранённых вариантов. Настройте стол и нажмите «Сохранить».",108,85);
            for(int i=0;i<count;i++)
            {
                string name=names[page*6+i];
                var b=Btn(dialog,name,30,113+59*i,480,51,() => { CloseModal(); app.Load(name); });
                b.image.color=Hex("E5F3EA");
            }
            if(n>6)
            {
                float y=117+count*59;
                Btn(dialog,"Назад",30,y,154,50,() => LoadPage(page-1)).interactable=page>0;
                Label(dialog,(page+1)+" / "+((n+5)/6),188,y,164,50,17,muted,true,TextAnchor.MiddleCenter);
                Btn(dialog,"Далее",356,y,154,50,() => LoadPage(page+1),true).interactable=(page+1)*6<n;
            }
        }
    }
}
