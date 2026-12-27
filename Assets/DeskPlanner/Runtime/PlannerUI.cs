using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace DeskPlanner
{
    // All coordinates are in canvas units, measured from the top left.
    public sealed partial class PlannerUI : MonoBehaviour
    {
        Planner app;
        Canvas canvas;
        Font font;
        Sprite rounded;
        RectTransform root, bar, studio, leave, tools, views, scan, target, arActions, actions;
        RectTransform sheet, dialog, notice, bubble, shift, sizes, rotation, welcome, disclosure;
        RectTransform tabs, status, material, divider, properties, toolLabel, collapse, reopen;
        Text welcomeText, mountCaption, listCaption;
        Button pcPosition, dimensions, gaps, mount, removeItem;
        RectTransform deskTabs, editActions;
        Button moveDesk, finishDesk, undo, redo;
        bool deskShift;
        readonly Button[] steps = new Button[3];
        readonly int[] cm = { 1, 4, 10 };
        int step;
        Text title, spec, clearance, angle, finish, hint, tip, fps, toast, editingHint, deskHint;
        Button contours, rearView, place, save, arSave, help;
        readonly Button[] objects = new Button[5], inches = new Button[3],
                          finishes = new Button[3], viewsList = new Button[3];
        readonly string[] labels = { "Монитор", "Системный блок", "Клавиатура", "Мышь", "Стол" };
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
            ReleasePreview();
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
            var list=Btn(tools,"Свои предметы",20,6,180,42,ShowExtras,false,16);
            toolLabel=(RectTransform)list.transform;
            list.image.color=mint;
            listCaption=list.GetComponentInChildren<Text>();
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
            title=Label(tools,"",20,114,170,38,22,ink,true);
            spec=Label(tools,"",190,114,124,38,15,muted,false,TextAnchor.MiddleRight);
            properties=Node(tools,"Properties",20,159,294,102);
            sizes=Node(properties,"Sizes",0,0,294,46);
            for(int i=0;i<3;i++)
            {
                int index=i;
                inches[i]=Btn(sizes,screens[i]+"″",100*i,0,94,46,() => app.SetSize(screens[index]),false,20);
            }
            dimensions=Btn(properties,"Размеры",0,0,142,46,ShowDimensions);
            dimensions.image.color=mint;
            gaps=Btn(properties,"Зазоры",152,0,142,46,ShowClearances);
            gaps.image.color=Hex("E6F2EE");
            pcModel=Btn(properties,"Модель ПК",0,0,142,46,ShowPC);
            pcModel.image.color=mint;
            pcAttachment=Btn(properties,"Крепление",0,56,142,46,ShowVesa);
            pcAttachment.image.color=Hex("E6F2EE");
            pcDetail=Btn(properties,"Крупный план",152,56,142,46,()=>app.SetView(app.View==3?0:3));
            pcCase=Btn(properties,"Корпус",0,56,142,46,ShowCase);
            pcCase.image.color=Hex("E6F2EE");
            pcPosition=Btn(properties,"Разместить ПК",152,56,142,46,ShowPlacement);
            pcPosition.image.color=Hex("E6F2EE");
            mount=Btn(properties,"Крепление",0,56,142,46,ShowMount);
            mount.image.color=mint;
            mountCaption=mount.GetComponentInChildren<Text>();
            removeItem=Btn(properties,"Удалить",152,56,142,46,ConfirmRemove);
            removeItem.image.color=Hex("FBECE5");
            removeItem.GetComponentInChildren<Text>().color=bad;
            editingHint=Label(properties,"",0,56,294,46,16,muted);
            deskHint=Label(properties,"Высота 75 см",152,0,142,46,16,muted,false,TextAnchor.MiddleCenter);
            deskTabs=Node(properties,"Desk tabs",0,56,294,46);
            moveDesk=Btn(deskTabs,"Сдвиг",0,0,142,46,()=>{deskShift=true;app.ClickSound();Refresh();});
            finishDesk=Btn(deskTabs,"Отделка",152,0,142,46,()=>{deskShift=false;app.ClickSound();Refresh();});
            shift=Node(tools,"Shift",20,275,294,102);
            Label(shift,"Шаг",0,0,60,46,16,ink,true);
            for(int i=0;i<3;i++)
            {
                int index=i;
                steps[i]=Btn(shift,cm[i]+" см",63+79*i,0,73,46,() => {
                    step=index;
                    app.ClickSound();
                    Refresh();
                });
            }
            string[] move={"Влево","Вправо","Ближе","Дальше"};
            for(int i=0;i<4;i++)
            {
                int dx=i==0?-1:i==1?1:0, dz=i==2?-1:i==3?1:0;
                Btn(shift,move[i],75*i,56,69,46,() => app.Nudge(dx*cm[step],dz*cm[step]),false,15)
                    .image.color=Hex("EDF4EF");
            }
            rotation=Node(tools,"Rotation",20,390,294,46);
            Btn(rotation,"-5°",0,0,94,46,() => app.Turn(-5)).image.color=Hex("EDF4EF");
            angle=Label(rotation,"",98,0,98,46,16,muted,false,TextAnchor.MiddleCenter);
            Btn(rotation,"+5°",200,0,94,46,() => app.Turn(5)).image.color=Hex("EDF4EF");
            material=Node(tools,"Finish",20,275,294,97);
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
            var alert=Btn(tools,"Конфликт",20,446,294,52,FocusProblem,true,16);
            alert.image.color=bad;
            status=(RectTransform)alert.transform;
            clearance=alert.GetComponentInChildren<Text>();
            Set(clearance.rectTransform,9,0,276,52);
            editActions=Node(tools,"History",20,448,294,46);
            undo=Btn(editActions,"Отменить",0,0,142,46,app.Undo);
            redo=Btn(editActions,"Повторить",152,0,142,46,app.Redo);
            undo.image.color=redo.image.color=Hex("E6F2EE");
            arActions=Node(tools,"AR tools",14,512,306,46);
            Btn(arActions,"Перенести",0,0,104,46,() => app.AR.ResetFloor(),false,15);
            Btn(arActions,"Открыть",106,0,90,46,ShowLoad,false,15);
            arSave=Btn(arActions,"Сохранить",198,0,108,46,ShowSave,true,15);
        }

        void FocusProblem()
        {
            int mask=app.Validation.mask;
            if((mask & (1<<app.Selected))!=0 && app.Selected!=4)
            {
                ShowClearances();
                return;
            }
            for(int i=0;i<5+app.Data.ExtraCount;i++)
                if(i!=4 && (mask & (1<<i))!=0) { app.Select(i); return; }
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
            rearView=Btn(views,"Сзади",407,7,96,46,()=>app.SetView(4));
            caseDetail=Btn(views,"Крупный план",407,7,145,46,()=>app.SetView(app.View==3?0:3),false,16);
            target=Box(root,"Floor target",0,0,12,12,white,6);
            target.gameObject.AddComponent<Outline>().effectColor=ink;
            welcome=Card(root,"AR welcome",0,243,568,206);
            Label(welcome,"ПРИМЕРКА В AR",30,24,500,24,15,green,true);
            Label(welcome,"Где поставить стол?",30,56,510,45,31,ink,true);
            welcomeText=Label(welcome,"",30,108,508,76,19,ink);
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

        static string Number(float cm) => cm.ToString("0.#",CultureInfo.InvariantCulture).Replace('.',',');
        static string Footprint(Layout data,int id) =>
            Number(data.Mm(id,0)*.1f)+" × "+Number(data.Mm(id,1)*.1f)+" см";

        string ItemName(int id) => id==1?app.Data.PcName:id<5?labels[id]:app.Data.ExtraName(id);

        public void Refresh()
        {
            if(!root)return;
            var data=app.Data;
            var result=app.Validation;
            int id=app.Selected;
            bool monitor=id==0, pc=id==1, desk=id==4;
            for(int i=0;i<5;i++)
            {
                bool issue=(result.mask & 1<<i)!=0;
                objects[i].image.color=i==id?mint:issue?Hex("FFDFD4"):milk;
            }
            for(int i=0;i<3;i++)
            {
                Choose(inches[i],screens[i]==data.size);
                Choose(finishes[i],i==data.finish);
                Choose(viewsList[i],i==app.View);
                Choose(steps[i],step==i);
            }
            Choose(contours,app.Contours);
            Visible(rearView,data.pcVesa!=0);
            Choose(rearView,app.View==4);
            title.text=ItemName(id);
            mountCaption.text=data.monitorArm?"Кронштейн":"Подставка";
            listCaption.text=data.ExtraCount>0?"Свои предметы · "+data.ExtraCount:"+ Свой предмет";
            toolLabel.GetComponent<Image>().color=id>4?green:mint;
            listCaption.color=id>4?white:green;
            spec.text=monitor?data.size+"″ · "+Number(data.Mm(0,0)*.1f)+" см":Footprint(data,id);
            finish.text=wood[data.finish];

            // Recompute the entire inspector for every selection, plan and reset.
            Visible(sizes,monitor);
            bool enclosure=pc && data.pcModel!=1;
            bool board=pc && !enclosure;
            Visible(pcModel,pc);
            Visible(pcCase,enclosure);
            Visible(pcAttachment,board);
            Visible(pcDetail,board && !app.AR.Active);
            Visible(caseDetail,enclosure && !app.AR.Active);
            if(pc && !app.AR.Active)
            {
                var detail=enclosure?caseDetail:pcDetail;
                detail.GetComponentInChildren<Text>().text=app.View==3?"Весь стол":"Крупный план";
                Choose(detail,app.View==3);
            }
            Visible(dimensions,!monitor && !pc);
            Visible(gaps,!desk);
            Visible(pcPosition,enclosure);
            Visible(mount,monitor);
            Visible(removeItem,id>4);
            Visible(editingHint,!monitor && !desk && (!pc || (board && app.AR.Active)));
            Visible(deskTabs,desk);
            Choose(moveDesk,deskShift);
            Choose(finishDesk,!deskShift);
            Visible(shift,!desk || deskShift);
            Visible(material,desk && !deskShift);
            undo.interactable=app.CanUndo;
            redo.interactable=app.CanRedo;
            Visible(deskHint,desk);
            Set((RectTransform)gaps.transform,152,monitor?56:0,142,46);
            Set(editingHint.rectTransform,pc && data.pcModel==1?152:0,56,pc?142:id>4?146:294,46);
            editingHint.text=id>4?"Высота "+Number(data.Mm(id,2)*.1f)+" см":
                pc?(data.pcVesa!=0?"VESA "+data.pcVesa:"На столе"):
                id==2?"Перетащите клавиатуру или выберите шаг и направление.":
                id==3?"Зона движения мыши 20 × 20 см. Оставьте её свободной.":"";
            angle.text=Mathf.RoundToInt(Mathf.DeltaAngle(0,desk?data.yaw:data.Pose(pc && data.pcVesa!=0?0:id).angle))+"°";
            bool involved=(result.mask & (1<<id))!=0;
            Visible(status,!result.ok);
            clearance.text=result.ok?"":involved?result.message:"Есть пересечение. Показать";
            tip.text=involved?result.message:ItemName(id)+"   "+spec.text;
            bubble.GetComponent<Image>().color=involved?bad:ink;
            save.interactable=arSave.interactable=result.ok;
            welcomeText.text="Освободите место "+Footprint(data,4)+". Направьте камеру на пол и медленно перемещайте телефон до появления контура.";
        }

        public void ClearNotice() => Visible(notice,false);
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
            float w=stacked?636:334;
            float alertHeight=app.Validation.ok?0:62;
            float h=(stacked?298:active?564:510)+alertHeight;
            float x=stacked?(left+right-w)*.5f:right-w;
            float y=stacked?bottom-h:active?(top+bottom-626)*.5f:top+94;
            Set(tools,x,y,w,h);
            Set(reopen,right-158,bottom-56,158,56);
            Visible(arActions,active);
            Visible(divider,!stacked);
            Set(toolLabel,stacked?326:20,stacked?15:6,180,42);
            Set(collapse,stacked?514:208,stacked?15:6,106,42);
            Set(tabs,stacked?16:20,stacked?14:52,294,46);
            float col=stacked?16:20, other=stacked?326:20;
            float row=stacked?(active?70:96):114;
            Set(title.rectTransform,col,row,170,38);
            Set(spec.rectTransform,col+170,row,124,38);
            Set(properties,col,row+45,294,102);
            float moveY=stacked?70:275;
            Set(shift,other,moveY,294,102);
            Set(material,other,moveY,294,97);
            Set(rotation,other,moveY+115,294,46);
            Set(status,other,stacked?295:446,294,52);
            Set(editActions,other,stacked?237:448+alertHeight,294,46);
            Set(arActions,stacked?10:14,stacked?237:504+alertHeight,306,46);
            if(!active)
            {
                float viewsY=stacked && !folded?y-70:bottom-60;
                float viewsWidth=caseDetail.gameObject.activeSelf?559:app.Data.pcVesa!=0?510:408;
                Set(views,stacked && !folded?(left+right-viewsWidth)*.5f:left,viewsY,viewsWidth,60);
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
            if(active || folded || stacked || Modal || app.View>=3 || notice.gameObject.activeSelf)
            { Visible(bubble,false); return; }
            int id=app.Selected;
            float screenWidth=(float)Furniture.DisplayWidth(app.Data.size);
            float lift=id==0?.105f+screenWidth*.5625f:
                       id==1?app.Data.Mm(1,2)*.001f:id==4?.02f:id>=5?1f:.045f;
            Transform item=id==4?app.Table:app.ItemTransform(id);
            Vector3 anchor=id==1 && app.Data.pcVesa==0
                ? item.GetComponent<BoxCollider>().bounds.center+app.Table.up*(lift*.5f)
                : item.TransformPoint(0,lift,0);
            Vector3 pt=ar.Current.WorldToScreenPoint(anchor);
            bool inFrame=pt.z>0 && pt.x*k>left && pt.x*k<right-334 && pt.y*k>0 && pt.y*k<height;
            Visible(bubble,inFrame);
            if(!inFrame)return;
            float w=Mathf.Clamp(tip.preferredWidth+28,150,410);
            float x=Mathf.Clamp(pt.x*k-w*.5f,left,right-346-w);
            float y=Mathf.Clamp(height-pt.y*k-54,top+74,bottom-110);
            if(app.Data.pcModel!=0)
            {
                // Keep the entire monitor visible, including the logo, at any studio angle.
                // The inspector still identifies the selection if no nearby label fits.
                Rect screen=new Rect();
                for(int corner=0;corner<4;corner++)
                {
                    var world=app.Items[0].TransformPoint((corner%2-.5f)*screenWidth,
                        .105f+(corner/2)*screenWidth*.5625f,-.018f);
                    Vector3 pixel=ar.Current.WorldToScreenPoint(world);
                    float sx=pixel.x*k, sy=height-pixel.y*k;
                    if(corner==0)screen=new Rect(sx,sy,0,0);
                    else screen=Rect.MinMaxRect(Mathf.Min(screen.xMin,sx),Mathf.Min(screen.yMin,sy),
                        Mathf.Max(screen.xMax,sx),Mathf.Max(screen.yMax,sy));
                }
                if(screen.Overlaps(new Rect(x-6,y-6,w+12,54)))
                {
                    if(pt.x*k>=screen.xMax && screen.xMax+6+w<=right-346)x=screen.xMax+6;
                    else if(pt.x*k<=screen.xMin && screen.xMin-6-w>=left)x=screen.xMin-6-w;
                    else { Visible(bubble,false);return; }
                }
            }
            Set(bubble,x,y,w,42);
            Set(tip.rectTransform,10,0,w-20,42);
        }

        void ShowMount()
        {
            Open("Крепление монитора",386);
            Body("Подставка занимает на столе 24 × "+Number(app.Data.Mm(0,1)*.1f)+
                 " см. Кронштейн крепится зажимом 8 × 6 см к заднему краю.",104,70);
            Body("При перемещении экрана зажим сдвигается вдоль края. Вылет кронштейна до 60 см.",182,70);
            var stand=Btn(dialog,"Подставка",30,280,230,60,()=>{ if(app.SetMonitorArm(false))CloseModal(); });
            var arm=Btn(dialog,"Кронштейн",270,280,240,60,()=>{ if(app.SetMonitorArm(true))CloseModal(); });
            Choose(stand,!app.Data.monitorArm);
            Choose(arm,app.Data.monitorArm);
        }

        void ShowPlacement()
        {
            bool tower=app.Data.pcModel==0;
            Open("Размещение ПК",tower?522:462);
            Body("Выберите начальное место. Затем потяните корпус или сдвиньте кнопками в нужном направлении.",100,68);
            string[] names={"На стол","Под стол слева","Под стол справа","Рядом слева","Рядом справа"};
            for(int i=0;i<5;i++)
            {
                int mode=i;
                int row=(i+1)/2;
                var b=Btn(dialog,names[i],i==0 || i%2==1?30:276,183+62*row,i==0?480:234,54,
                    ()=>{CloseModal();app.PlacePC(mode);},false,18);
                b.image.color=i==0?mint:Hex("EDF4EF");
            }
            Body("На полу проверяются пересечения с опорами стола. Учитывайте также реальную мебель в комнате.",374,66);
            if(tower)Btn(dialog,"Размеры",30,444,480,52,ShowDimensions,false,18).image.color=mint;
        }

        void ShowClearances()
        {
            int id=app.Selected;
            var data=app.Data;
            bool floor=id==1 && data.pcOnFloor;
            bool fixedPc=id==1 && data.pcVesa!=0;
            int count=floor?2:(fixedPc?3:4)+data.ExtraCount;
            float y=106;
            Open("Зазоры · "+ItemName(id),292+36*count);
            void Value(string label,float gap)
            {
                bool split=float.IsInfinity(gap);
                float abs=Mathf.Abs(gap);
                string value=split?"На другом уровне":gap==0?"Касание":
                    (gap<0?"Пересечение  ":"")+(abs<.05f?"< 0,1":Number(abs))+" см";
                Label(dialog,label,30,y,245,35,17,ink);
                Label(dialog,value,276,y,234,35,17,gap<0?bad:split?muted:green,true,TextAnchor.MiddleRight);
                Stroke(dialog,30,y+35,480,1,line);
                y+=36;
            }
            if(floor)
            {
                Value("Левая опора",data.LegCm(-1));
                Value("Правая опора",data.LegCm(1));
            }
            else
            {
                if(!fixedPc)Value(id==0 && data.monitorArm?"Запас хода крепления":"Ближайший край",data.EdgeCm(id));
                for(int i=0;i<5+data.ExtraCount;i++)
                    if(i!=id && i!=4)Value(i==3?"Мышь и её зона":ItemName(i),data.ClearanceCm(id,i));
            }
            Body(fixedPc?"Крепление VESA "+data.pcVesa+" прилегает к монитору. Перемещайте и поворачивайте их вместе. Для снятия выберите «Крепление» → «На столе».":
                floor?"Для корпуса на полу показаны расстояния до опор стола. Предметы на столешнице выше корпуса.":
                "Зазоры считаются между частями на одной высоте. Для мыши учитывается зона 20 × 20 см, для монитора у края стола — его опора.",y+9,82);
            Btn(dialog,"Готово",30,y+107,480,52,CloseModal,true,18);
        }

        void ShowExtras()
        {
            int n=app.Data.ExtraCount;
            if(n==0){EditDimensions(true);return;}
            Open("Свои предметы",237+56*n);
            Body("Выберите предмет для настройки.",100,36);
            for(int i=0;i<n;i++)
            {
                int id=i+5;
                var btn=Btn(dialog,ItemName(id),30,144+56*i,480,48,()=>{CloseModal();app.Select(id);},false,17);
                var caption=btn.GetComponentInChildren<Text>();
                Set(caption.rectTransform,13,0,254,48);
                caption.alignment=TextAnchor.MiddleLeft;
                btn.image.color=app.Selected==id?mint:Hex("EDF4EF");
                Label(btn.transform,Footprint(app.Data,id),270,0,196,48,16,muted,false,TextAnchor.MiddleRight);
            }
            if(n<Layout.MaxExtras)
                Btn(dialog,"+ Добавить предмет",30,150+56*n,480,54,()=>EditDimensions(true),true,18);
            else Body("Для нового предмета удалите один из шести.",150+56*n,54);
        }

        void ConfirmRemove()
        {
            Open("Убрать предмет?",278);
            Body("Предмет «"+ItemName(app.Selected)+"» исчезнет из текущей расстановки. Сохранённые планы останутся без изменений.",103,86);
            Btn(dialog,"Отмена",30,202,210,49,CloseModal);
            Btn(dialog,"Убрать",250,202,260,49,()=>{CloseModal();app.RemoveSelectedExtra();},true);
        }

        InputField EntryBox(string name,string initial,float x,float y,float w,bool numeric)
        {
            var border=Box(dialog,name,x,y,w,52,line,10,true);
            var input=Box(border,"Input",2,2,w-4,48,white,8,true);
            var t=Label(input,"",10,0,w-24,48,19,ink,true,numeric?TextAnchor.MiddleCenter:TextAnchor.MiddleLeft);
            t.resizeTextForBestFit=false;
            t.horizontalOverflow=HorizontalWrapMode.Overflow;
            var entry=input.gameObject.AddComponent<InputField>();
            entry.targetGraphic=input.GetComponent<Image>();
            entry.textComponent=t;
            entry.characterLimit=numeric?6:20;
            entry.lineType=InputField.LineType.SingleLine;
            if(numeric)
            {
                entry.keyboardType=TouchScreenKeyboardType.DecimalPad;
                entry.onValidateInput=(s,i,c)=> (c>='0'&&c<='9') || c==',' || c=='.'?c:'\0';
            }
            entry.text=initial;
            return entry;
        }

        static int ReadMm(InputField input)
        {
            string s=input.text.Trim().Replace(',','.');
            if(!decimal.TryParse(s,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out decimal cmValue)
                || cmValue<0 || cmValue>1000 || decimal.Truncate(cmValue*10)!=cmValue*10)return -1;
            return (int)(cmValue*10);
        }

        void ShowDimensions() => EditDimensions(false);
        void EditDimensions(bool create)
        {
            int id=create?5:app.Selected;
            int axes=id==1 || id>=5?3:2;
            float y=create?198:155;
            float last=y+axes*78;
            Open(create?"Свой предмет":"Размеры · "+ItemName(id),last+117);
            InputField nameBox=null;
            if(create)
            {
                Label(dialog,"Название",30,104,144,52,18,ink,true);
                nameBox=EntryBox("Название","Предмет "+(app.Data.ExtraCount+1),180,104,330,false);
                Label(dialog,"Макет в виде блока на столе. Размеры в сантиметрах.",30,158,480,35,16,muted);
            }
            else Label(dialog,id==1?"Размеры стоящего корпуса в сантиметрах.":
                "Размеры в сантиметрах. Можно ввести число вручную.",30,100,480,44,16,muted);
            string[] names={"Ширина","Глубина","Высота"};
            var fields=new InputField[axes];
            for(int i=0;i<axes;i++)
            {
                int lo=Layout.MinMm(id,i), hi=Layout.MaxMm(id,i);
                int initial=create?(i==2?120:100):id==1?app.Data.CaseMm(i):app.Data.Mm(id,i);
                float row=y+i*78;
                Label(dialog,names[i],30,row,166,28,18,ink,true);
                Label(dialog,Number(lo*.1f)+"–"+Number(hi*.1f)+" см",30,row+28,168,26,15,muted);
                var input=fields[i]=EntryBox(names[i],Number(initial*.1f),265,row,176,true);
                int increment=id==3?1:id==4?50:10;
                void Adjust(int direction)
                {
                    int mm=ReadMm(input);
                    if(mm<0)mm=initial;
                    input.text=Number(Mathf.Clamp(mm+direction*increment,lo,hi)*.1f);
                }
                Btn(dialog,"−",202,row,54,52,()=>Adjust(-1),false,24).image.color=Hex("E6F2EE");
                Btn(dialog,"+",450,row,60,52,()=>Adjust(1),false,24).image.color=Hex("E6F2EE");
            }
            Btn(dialog,"Отмена",30,last+29,156,56,CloseModal);
            Btn(dialog,create?"Добавить":"Применить",196,last+29,314,56,()=>{
                var values=new int[3];
                for(int i=0;i<axes;i++)
                {
                    int mm=ReadMm(fields[i]);
                    if(mm<Layout.MinMm(id,i) || mm>Layout.MaxMm(id,i))
                    { Toast("Проверьте поле «"+names[i]+"». Точность до 0,1 см.");return; }
                    values[i]=mm;
                }
                if(axes==2)values[2]=app.Data.Mm(id,2);
                if(create && string.IsNullOrWhiteSpace(nameBox.text))
                { Toast("Введите название предмета");return; }
                bool valid=create?app.AddExtra(nameBox.text.Trim(),values[0],values[1],values[2]):
                    app.ResizeSelected(values[0],values[1],values[2]);
                if(valid)CloseModal();
            },true,18);
        }

        public void CloseModal()
        {
            ReleasePreview();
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
                Body("2. Проверьте зелёный контур "+Footprint(app.Data,4)+". Нажмите «Поставить стол». Для смены места нажмите «Перенести».",172,64);
                Body("3. Одним пальцем двигайте стол или предмет, двумя поворачивайте. Кнопка «Отменить» вернёт последний шаг.",240,62);
                Privacy(305);
                Btn(dialog,"Продолжить",30,429,480,51,CloseModal,true,18);
                return;
            }
            Open("Как настроить рабочее место",536);
            Body("1. Нажмите на ПК, затем «Модель ПК». Repka Pi 5 можно закрепить на мониторе через «Крепление».",105,55);
            Body("2. Нажмите «Размеры» для ввода габаритов или «Зазоры» для проверки. При пересечении появится предупреждение.",165,65);
            Body("3. Двигайте предметы и стол одним пальцем, поворачивайте двумя. Кнопка «Отменить» вернёт последний шаг.",235,65);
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
