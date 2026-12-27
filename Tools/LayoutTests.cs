// Standalone tests, run from the project root in PowerShell. No Unity import required.
// $mono = 'C:\Program Files\Unity\Hub\Editor\6000.6.9f1\Editor\Data\MonoBleedingEdge'
// $out = Join-Path $env:TEMP 'DeskPlannerLayoutTests.exe'
// & "$mono\bin\mono.exe" "$mono\lib\mono\4.5\mcs.exe" -codepage:utf8 "-out:$out" Assets/DeskPlanner/Runtime/Layout.cs Tools/LayoutTests.cs
// if ($LASTEXITCODE -eq 0) { & "$mono\bin\mono.exe" $out }

using System;
using DeskPlanner;

static class LayoutTests
{
    static int passed, failed;

    static void Test(string name, Action<Layout> check)
    {
        try
        {
            check(new Layout());
            passed++;
            Console.WriteLine("PASS  " + name);
        }
        catch (Exception ex)
        {
            failed++;
            Console.Error.WriteLine("FAIL  " + name + " - " + ex.Message);
        }
    }

    static void Expect(bool condition, string reason)
    {
        if (!condition) throw new Exception(reason);
    }

    static void Verify(Layout l, int mask, bool outside, string text = null)
    {
        Result r = l.Check();
        Expect(r.mask == mask, "mask was " + r.mask + ", expected " + mask);
        Expect(r.outside == outside, "outside was " + r.outside);
        Expect(r.ok == (mask == 0) && r.ok == l.IsValid(), "wrong validity");
        Expect(!String.IsNullOrEmpty(r.message), "missing message");
        if (text != null) Expect(r.message.Contains(text), r.message);
    }

    static void Gap(Layout l, float expected)
    {
        float actual = l.Check().gap;
        Expect(Math.Abs(actual - expected) < .0001f, "gap was " + actual + ", expected " + expected);
        Near(l.ClearanceCm(0,1), expected);
        Near(l.ClearanceCm(1,0), expected);
    }

    static void Near(float actual, double expected)
    {
        Expect(Math.Abs(actual - expected) < .0002, "expected " + expected + " cm, got " + actual);
    }

    static int Main()
    {
        Test("initial layout, local axes and neutral success", l => {
            Expect(l.items[0].z > 0 && l.items[2].z < 0 && l.items[3].z < 0, "wrong Z axis");
            Verify(l, 0, false, "без пересечений");
            Gap(l, 7.5f);
        });
        Test("27 and 32 inch screens, then 4 cm to the left", l => {
            l.size = 27;
            Verify(l, 0, false);
            Gap(l, 4f);
            l.size = 32;
            Verify(l, 3, false, "1,5 см");
            Gap(l, -1.5f);
            l.items[0].x -= .04f;
            Verify(l, 0, false);
            Gap(l, 2.5f);
        });
        Test("touching is legal, 0.1 mm of overlap is detected", l => {
            l.size = 32;
            l.items[0].x = -.015f;
            Verify(l, 0, false);
            Gap(l, 0);
            l.items[0].x += .0001f;
            Verify(l, 3, false);
            Gap(l, -.01f);
        });
        Test("copy is deep and independent", l => {
            l.finish = 2;
            l.yaw = -75f;
            l.size = 27;
            l.items[0].angle = 5f;
            Layout c = l.Copy();
            Expect(c.finish == 2 && c.yaw == -75f && c.size == 27 && c.items[0].angle == 5f,
                   "lost properties");
            c.items[0].angle = 90f;
            c.items[3] = null;
            Expect(l.items[0].angle == 5f && l.items[3] != null && l.IsValid(), "shared poses");
        });
        Test("desk rotation and finish preserve clearance", l => {
            l.finish = 1;
            l.yaw = 83f;
            Verify(l, 0, false);
            Gap(l, 7.5f);
        });
        Test("display overhang vs support overhang", l => {
            l.items[0].x = -.48f;
            Verify(l, 0, false);
            l.items[0].x -= .01f;
            Verify(l, 1, true, "1 см");
        });
        Test("support depth depends on screen size", l => {
            l.items[0].z = .21f;
            Verify(l, 0, false);
            l.size = 27;
            Verify(l, 1, true, "2 см");
            l.size = 32;
            l.items[0].x = -.04f;
            Verify(l, 1, true, "3 см");
        });
        Test("rotated keyboard overhang and base collision", l => {
            l.items[2].angle = 90f;
            Verify(l, 5, true, "8 см");
        });
        Test("keyboard may fit underneath a rotated screen", l => {
            l.items[0].angle = 90f;
            Verify(l, 0, false);
            l.items[1] = new ItemPose(0f, -.25f, 90f);
            Gap(l, -1.5f);
            Expect((l.Check().mask & 3) == 3, "missing screen collision");
        });
        Test("diagonal SAT, positive Y rotation sends local Z toward X", l => {
            l.items[0] = new ItemPose(-.18f, .09f, -45f);
            Action<float> place = d => {
                float t = d / (float)Math.Sqrt(2);
                l.items[2] = new ItemPose(-.18f + t, .09f - t, -45f);
            };
            place(.175f);
            Verify(l, 0, false);
            place(.155f);
            Verify(l, 5, false, "1 см");
        });
        Test("mouse travel zone crosses edge but body fits", l => {
            l.items[3].z = -.21f;
            Verify(l, 8, true, "Зона мыши");
            Verify(l, 8, true, "1 см");
        });
        Test("mouse travel zone blocked by either neighbour", l => {
            l.items[3].x = .26f;
            Verify(l, 10, false, "1 см");
            l.items[3].x = .23f;
            Verify(l, 12, false, "1 см");
            l.items[3].x = .24f;
            l.items[3].angle = 45f;
            Verify(l, 0, false);
        });
        Test("all conflicts contribute to the bit mask", l => {
            l.size = 32;
            l.items[2].x = -.06f;
            l.items[3].z = -.21f;
            Verify(l, 15, true);
            Gap(l, -1.5f);
        });
        Test("pre-resize plans with zero dimension fields use the original meshes", l => {
            int[,] expected = { {550,180,414},{220,440,450},{440,150,32},{68,115,40},{1200,600,750} };
            for (int id=0; id<5; id++)
            for (int axis=0; axis<3; axis++)
                Expect(l.Mm(id,axis)==expected[id,axis], "bad default dimension");
            l.size=27;
            Expect(l.Mm(0,0)==620 && l.Mm(0,1)==220 && l.Mm(0,2)==454,"27 inch preset");
            l.size=32;
            Expect(l.Mm(0,0)==730 && l.Mm(0,1)==240 && l.Mm(0,2)==516,"32 inch preset");
            Expect(!l.SetDimensions(0,550,180,414) && !l.SetDimensions(5,1,1,1),"unexpected editable id");
        });
        Test("inclusive size limits and atomic rejection", l => {
            int[,] low = { {120,250,250},{250,100,32},{45,80,40},{1000,500,750} };
            int[,] high = { {350,600,600},{520,240,32},{100,160,40},{2000,1000,750} };
            for (int id=1; id<=4; id++)
            {
                int i=id-1;
                Expect(l.SetDimensions(id,low[i,0],low[i,1],low[i,2]),"minimum");
                for(int axis=0; axis<3; axis++)
                {
                    Expect(Layout.MinMm(id,axis)==low[i,axis] && Layout.MaxMm(id,axis)==high[i,axis],"bad bounds");
                    Expect(l.Mm(id,axis)==low[i,axis],"minimum ignored");
                    foreach (int bad in new[]{low[i,axis]-1,high[i,axis]+1,int.MaxValue,int.MinValue})
                    {
                        int[] v = {high[i,0],high[i,1],high[i,2]};
                        v[axis]=bad;
                        Expect(!l.SetDimensions(id,v[0],v[1],v[2]),"accepted out-of-range value");
                        for (int k=0;k<3;k++) Expect(l.Mm(id,k)==low[i,k],"partial write");
                    }
                }
                Expect(l.SetDimensions(id,high[i,0],high[i,1],high[i,2]),"maximum");
                for (int k=0;k<3;k++) Expect(l.Mm(id,k)==high[i,k],"maximum ignored");
                if (id!=1) Expect(l.SetDimensions(id,low[i,0],low[i,1],0),"fixed height");
            }
        });
        Test("deep copies preserve new dimensions and floor placement", l => {
            l.pcOnFloor=true;
            l.items[1].x=-.25f;
            l.SetDimensions(1,185,420,513);
            l.SetDimensions(2,384,145,32);
            l.SetDimensions(3,62,107,40);
            l.SetDimensions(4,1480,750,750);
            Layout c=l.Copy();
            Verify(c,0,false);
            Expect(c.pcOnFloor && c.items[1].x==-.25f,"lost floor position");
            for(int i=1;i<=4;i++) for(int a=0;a<3;a++) Expect(c.Mm(i,a)==l.Mm(i,a),"lost dimensions");
            c.SetDimensions(4,1000,500,750);
            c.pcOnFloor=false;
            Expect(l.Mm(4,0)==1480 && l.pcOnFloor,"shared modifications");
        });
        Test("edge clearance uses supports and 20 cm travel area", l => {
            Near(l.EdgeCm(0),9); Near(l.EdgeCm(1),3); Near(l.EdgeCm(2),6.5); Near(l.EdgeCm(3),4);
            Near(l.ClearanceCm(0,2),11.5);
            Near(l.ClearanceCm(2,3),1);
            Near(l.ClearanceCm(1,3),0);
            Near(l.ClearanceCm(0,3),Math.Sqrt(90));
            l.SetDimensions(3,100,160,40);
            l.items[3].angle=75;
            Near(l.EdgeCm(3),4);
            Near(l.ClearanceCm(3,2),1);
            l.SetDimensions(4,1000,500,750);
            Near(l.EdgeCm(0),4); Near(l.EdgeCm(1),-7); Near(l.EdgeCm(2),1.5); Near(l.EdgeCm(3),-1);
            Verify(l,10,true);
        });
        Test("resizing a device updates pair and edge measurements", l => {
            l.SetDimensions(1,300,440,450);
            Gap(l,3.5f);
            Near(l.EdgeCm(1),-1); Near(l.ClearanceCm(1,3),-4);
            l.SetDimensions(2,520,180,32);
            Near(l.EdgeCm(2),5); Near(l.ClearanceCm(2,3),-3);
            Verify(l,14,true);
            l.SetDimensions(4,1600,800,750);
            Verify(l,14,false);
        });
        Test("focused error wins without hiding other mask bits", l => {
            l.size=32;
            l.items[3].z=-.21f;
            l.items[2].x=-.06f;
            Result screen=l.Check(0), keyboard=l.Check(2), mouse=l.Check(3);
            Expect(screen.mask==15 && keyboard.mask==15 && mouse.mask==15 && screen.outside,"incomplete mask");
            Expect(screen.message.Contains("Монитор и ПК") && screen.message.Contains("1,5 см"),screen.message);
            Expect(keyboard.message.Contains("Зона мыши и клавиатура"),keyboard.message);
            Expect(mouse.message.Contains("за краем"),mouse.message);
        });
        Test("floor PC is separate from devices and may stand beyond the desk", l => {
            Expect(float.IsPositiveInfinity(l.LegCm(-1)) && float.IsPositiveInfinity(l.LegCm(1)),"legs on desktop");
            l.pcOnFloor=true;
            l.size=32;
            foreach (float x in new[]{-.25f,.25f,0f,-1.2f,1.2f})
            {
                l.items[1].x=x;
                Verify(l,0,false);
                Expect(float.IsPositiveInfinity(l.EdgeCm(1)) && float.IsPositiveInfinity(l.Check().gap),"desk bounds on floor");
                foreach (int id in new[]{0,2,3})
                    Expect(float.IsPositiveInfinity(l.ClearanceCm(id,1)) && float.IsPositiveInfinity(l.ClearanceCm(1,id)),
                           "objects on different levels collide");
            }
            l.items[1].x=0;
            Expect(l.SetDimensions(1,350,600,600),"largest PC");
            Verify(l,0,false);
            Near(l.LegCm(-1),28.5); Near(l.LegCm(1),28.5);
        });
        Test("feet on both sides, rotated case and outer corners", l => {
            l.pcOnFloor=true;
            foreach(int side in new[]{-1,1})
            {
                l.items[1]=new ItemPose(side*.25f,0);
                Near(l.LegCm(side),10); Near(l.LegCm(-side),60);
                l.items[1].angle=90;
                Near(l.LegCm(side),-1);
                Verify(l,18,false,"ножка стола");
                l.items[1]=new ItemPose(side*.503f,.501f);
                Near(l.LegCm(side),0);
                Verify(l,0,false);
                l.items[1].z-=.0001f;
                Verify(l,18,false);
                l.items[1]=new ItemPose(side*.686f,.541f);
                Near(l.LegCm(side),5);
                Verify(l,0,false);
            }
        });
        Test("foot boundaries scale independently in width and depth", l => {
            l.pcOnFloor=true;
            l.SetDimensions(1,120,250,460);
            l.items[3].z=-.14f;
            foreach (int w in new[]{1000,1200,1630,2000})
            foreach (int d in new[]{500,600,820,1000})
            foreach (int side in new[]{-1,1})
            foreach (int angle in new[]{0,13,45,75,90,120,180,-33})
            {
                l.SetDimensions(4,w,d,750);
                double a=angle*Math.PI/180;
                double c=Math.Abs(Math.Cos(a)),s=Math.Abs(Math.Sin(a));
                double near=.46*w/1200-(.06*c+.125*s);
                l.items[1]=new ItemPose((float)(side*near),0,angle);
                Near(l.LegCm(side),0); Verify(l,0,false);
                l.items[1].x+=side*.0001f;
                Verify(l,18,false);
                // At 0/90 degrees the case spans the foot at the Z boundary.
                if (angle==0 || angle==90)
                {
                    l.items[1]=new ItemPose((float)(side*.503*w/1200),(float)(.281*d/600+.125*c+.06*s),angle);
                    Near(l.LegCm(side),0); Verify(l,0,false);
                    l.items[1].z-=.0001f;
                    Verify(l,18,false);
                }
            }
        });
        Test("old saves without extras, input limits and fallback placement", l => {
            l.extras=null;
            Verify(l,0,false);
            Expect(l.ExtraCount==0 && l.Pose(1)==l.items[1] && l.Pose(4)==null,"legacy IDs");
            Expect(l.AddExtra("   ",50,50,50)<0 && l.AddExtra("A\nB",50,50,50)<0,"blank or control character");
            Expect(l.AddExtra("123456789012345678901",10,10,10)<0,"overlong name");
            Expect(l.AddExtra("A",1201,10,10)<0 && l.AddExtra("A",10,601,10)<0,"too large for this desk");
            Expect(l.AddExtra("A",9,10,10)<0 && l.AddExtra("A",10,9,10)<0 &&
                   l.AddExtra("A",10,10,9)<0 && l.AddExtra("A",10,10,1501)<0,"invalid new dimensions");
            Expect(l.AddExtra("  Весь стол  ",1200,600,10)==5 && l.ExtraCount==1,"exact fit");
            Expect(l.ExtraName(5)=="Весь стол" && l.Pose(5).x==0 && l.Pose(5).z==0,"fallback not centred");
            Near(l.EdgeCm(5),0);
            Verify(l,47,false,"Весь стол");
            Expect(l.SetDimensions(5,2000,1000,1500),"maximum dimensions");
            Expect(!l.SetDimensions(5,2001,10,10) && !l.SetDimensions(5,10,1001,10) &&
                   !l.SetDimensions(5,10,10,0),"invalid resize");
            Expect(l.Mm(5,0)==2000 && l.Mm(5,1)==1000 && l.Mm(5,2)==1500,"partial write");
            Verify(l,47,true,"за краем");
            l.RemoveExtra(5);
            Verify(l,0,false);
        });
        Test("six free spots, copied transforms, compact removal and highest mask bit", l => {
            for(int i=0;i<6;i++) Expect(l.AddExtra("№"+i,40,40,100)==5+i,"addition order");
            Expect(l.ExtraCount==Layout.MaxExtras && l.items.Length==4,"capacity");
            Expect(l.AddExtra("Лишний",10,10,10)==-1 && l.ExtraCount==6,"seventh extra");
            Verify(l,0,false);
            Layout c=l.Copy();
            Expect(c.RenameExtra(5,"12345678901234567890") && !c.RenameExtra(5,""),"rename");
            Expect(c.SetDimensions(5,10,10,10) && !c.SetDimensions(11,10,10,10),"resize");
            c.Pose(5).angle=30;
            Expect(l.ExtraName(5)=="№0" && l.Pose(5).angle==0 && l.Mm(5,0)==40,"extras shared");
            c.RemoveExtra(6);
            c.RemoveExtra(4);
            c.RemoveExtra(10);
            Expect(c.ExtraCount==5 && c.ExtraName(6)=="№2" && c.ExtraName(9)=="№5","bad IDs after removal");
            l.Pose(10).x=l.Pose(5).x;
            l.Pose(10).z=l.Pose(5).z;
            Verify(l,(1<<5)|(1<<10),false,"№5");
            Near(l.ClearanceCm(5,10),-4);
        });
        Test("low accessories pass under display until their height exceeds 105 mm", l => {
            int id=l.AddExtra("Колонка",100,30,105);
            ItemPose p=l.Pose(id);
            p.x=-.20f; p.z=.12f;
            Verify(l,0,false);
            Near(l.ClearanceCm(id,0),3);
            l.SetDimensions(id,100,30,106);
            Verify(l,33,false,"Колонка");
            Near(l.ClearanceCm(0,id),-3.3);
            Near(l.ClearanceCm(id,0),-3.3);
            p.x=-.55f; p.z=0;
            Near(l.EdgeCm(id),0);
            p.angle=90;
            Near(l.EdgeCm(id),3.5);
            p.angle=45;
            Near(l.EdgeCm(id),5-6.5/Math.Sqrt(2));
            p.x=-.57f;
            Verify(l,32,true,"Колонка");
        });
        Test("extra blocks the fixed mouse zone without touching the mouse", l => {
            int id=l.AddExtra("Чашка",20,20,90);
            l.Pose(id).x=.18f; l.Pose(id).z=-.23f;
            Verify(l,40,false,"Зона мыши и «Чашка»");
            Near(l.ClearanceCm(id,3),-4);
            Near(l.ClearanceCm(3,id),-4);
            l.pcOnFloor=true;
            l.items[1].x=.18f;
            Expect(float.IsPositiveInfinity(l.ClearanceCm(1,id)),"floor collision with accessory");
            l.size=32;
            l.pcOnFloor=false;
            l.items[1].x=.46f;
            Expect(l.Check(id).message.Contains("Чашка") && l.Check(0).message.Contains("Монитор"),"extra priority");
            Verify(l,43,false);
        });
        Test("arm replaces the base while its clamp remains on the back edge", l => {
            int id=l.AddExtra("Коврик",180,100,10);
            l.Pose(id).x=0; l.Pose(id).z=.12f;
            Verify(l,33,false);
            l.monitorArm=true;
            Near(l.ArmZ*100,27);
            Verify(l,0,false);
            Near(l.ClearanceCm(0,id),7);
            Expect(l.Copy().monitorArm,"arm lost in copy");
            l.SetDimensions(id,10,10,10);
            l.Pose(id).x=.035f;
            l.Pose(id).z=l.ArmZ;
            Verify(l,33,false);
            l.items[0].angle=75;
            Verify(l,33,false);
            l.RemoveExtra(id);
            Verify(l,0,false);
        });
        Test("swivel panel and horizontal arm use independent geometry and height intervals", l => {
            l.monitorArm=true;
            l.items[0].z=.03f;
            int id=l.AddExtra("Лампа",10,20,239);
            l.Pose(id).z=.15f; l.Pose(id).x=0;
            Verify(l,0,false);
            l.SetDimensions(id,10,20,240);
            Verify(l,33,false);
            l.size=27; // a taller panel raises the beam
            Verify(l,0,false);
            l.Pose(id).x=.13f; l.Pose(id).z=.03f;
            Verify(l,33,false);
            l.items[0].angle=90;
            Verify(l,0,false);
            l.Pose(id).x=0; l.Pose(id).z=.15f;
            Verify(l,33,false);
        });
        Test("clamp edge, monitor centre and arm reach are bounded inclusively", l => {
            l.monitorArm=true;
            l.items[0].x=-.56f;
            Verify(l,0,false);
            Near(l.EdgeCm(0),0);
            l.items[0].x-=.0001f;
            Verify(l,1,true,"Зажим");
            l.items[0].x=0;
            l.items[0].z=.21f;
            Verify(l,0,false);
            l.items[0].z+=.0001f;
            Verify(l,1,true,"6 см");
            l.items[0].z=-.3f;
            Verify(l,0,false);
            l.items[0].z-=.0001f;
            Verify(l,1,true,"Центр");
            l.SetDimensions(4,1200,1000,750);
            Near(l.ArmZ*100,47);
            l.items[0].z=-.13f;
            Verify(l,0,false);
            l.items[0].z-=.0001f;
            Verify(l,1,true,"60 см");
        });
        Test("model changes preserve the tower, desktop pose and legacy defaults", l => {
            Expect(l.pcModel==0 && l.pcVesa==0 && l.PcName=="Системный блок","legacy defaults");
            Expect(l.SetDimensions(1,182,367,399),"custom tower dimensions");
            l.SetDimensions(4,1600,600,750);
            l.items[1]=new ItemPose(.54f,.03f,12);
            Expect(l.SetPcModel(1) && l.PcName=="Repka Pi 5","Pi selection");
            Expect(l.Mm(1,0)==89 && l.Mm(1,1)==58 && l.Mm(1,2)==21,"Pi envelope");
            Expect(!l.SetDimensions(1,220,440,450),"resized Pi");
            Verify(l,0,false);
            Expect(l.SetVesa(100) && l.SetPcModel(1) && l.pcVesa==100,"repeated selection detached plate");
            Layout c=l.Copy();
            Expect(c.SetPcModel(2) && c.PcName=="Repka 5 Mini-ITX" && c.pcVesa==0,"switch to Mini-ITX");
            Expect(c.Mm(1,0)==80 && c.Mm(1,1)==310 && c.Mm(1,2)==300 && c.pcOpen,"upright Mini-ITX");
            Expect(!c.SetDimensions(1,220,440,450) && !c.SetVesa(75),"editable or mounted Mini-ITX");
            Verify(c,0,false);
            Expect(c.items[1].x==.54f && c.items[1].z==.03f && c.items[1].angle==12,"lost pose");
            Expect(c.SetPcModel(0) && !c.SetVesa(100),"tower selection");
            Expect(c.Mm(1,0)==182 && c.Mm(1,1)==367 && c.Mm(1,2)==399,"lost tower size");
            Expect(l.pcModel==1 && l.pcVesa==100,"shared state");
        });
        Test("fresh plans start with an open, upright Mini-ITX on the right", l => {
            Layout c=Layout.NewPlan();
            Expect(c.pcModel==2 && c.pcOpen && c.pcFace==0 && !c.pcOnFloor && c.pcVesa==0 &&
                c.items[1].x>0,"new plan defaults");
            Verify(c,0,false);
            Gap(c,13);
            for(int face=0; face<6; face++)
            {
                c.pcFace=face;
                foreach(bool open in new[]{true,false})
                {
                    c.pcOpen=open;
                    Verify(c,0,false);
                    Expect(c.EdgeCm(1)>0 && c.ClearanceCm(1,3)>0,"no clearance at face "+face);
                    Layout copy=c.Copy();
                    Expect(copy.pcFace==face && copy.pcOpen==open && copy.pcModel==2,"copy lost orientation");
                }
            }
            Expect(Layout.NewPlan().pcFace==0 && Layout.NewPlan().pcOpen && l.pcModel==0,"shared defaults");
        });
        Test("case dimensions stay upright while collision boxes follow all six support faces", l => {
            foreach(int model in new[]{0,2})
            {
                l.SetPcModel(model);
                int w=model==0?207:80, d=model==0?427:310, h=model==0?473:300;
                int[,] rows={{w,d,h},{w,d,h},{h,d,w},{h,d,w},{w,h,d},{w,h,d}};
                for(int face=0; face<6; face++)
                {
                    l.pcFace=face;
                    l.pcOpen=face%2!=0;
                    if(model==0) Expect(l.SetDimensions(1,w,d,h),"resize on a side");
                    for(int axis=0; axis<3; axis++)
                    {
                        Expect(l.CaseMm(axis)==rows[0,axis],"nominal size changed");
                        Expect(l.Mm(1,axis)==rows[face,axis],"wrong axis swap");
                    }
                    Expect(l.SetPcModel(model) && l.pcFace==face && l.pcOpen==(face%2!=0),"reselect changed case");
                }
            }
            Expect(l.SetPcModel(1) && !l.pcOpen && l.pcFace==0,"Pi inherited open case");
            Expect(l.SetPcModel(2) && l.pcOpen && l.pcFace==0,"Mini not open and vertical");
            l.pcFace=3;
            Expect(l.SetPcModel(0) && !l.pcOpen && l.pcFace==0 && l.Mm(1,0)==207,"tower reset");
        });
        Test("Mini-ITX fits after switching between PC variants and returns to a tower", l => {
            foreach(int start in new[]{0,1,2,3})
            {
                Layout c=l.Copy();
                if(start==1) { c.pcOnFloor=true; c.items[1]=new ItemPose(-1.3f,.6f,37); }
                if(start>=2) c.SetPcModel(1);
                if(start==3) c.SetVesa(100);
                Expect(c.SetPcModel(2) && c.pcOnFloor==(start==1) && c.pcVesa==0,"wrong supporting surface");
                Verify(c,0,false);
                if(start==1) Expect(float.IsPositiveInfinity(c.EdgeCm(1)) && c.items[1].angle==37,"floor pose lost");
                else Near(c.EdgeCm(1),10);
                Expect(c.ClearanceCm(1,3)>0 && c.ClearanceCm(1,2)>0,"blocked input devices");
                Expect(c.SetPcModel(0),"back to tower");
                Verify(c,0,false);
            }
        });
        Test("Mini-ITX keeps a valid manual pose and tracks mouse clearance on each side", l => {
            l.SetPcModel(1);
            l.items[1]=new ItemPose(-.44f,.12f,90);
            l.SetPcModel(2);
            Verify(l,0,false);
            Expect(l.items[1].x==-.44f && l.items[1].z==.12f && l.items[1].angle==90,"manual pose changed");
            l.SetPcModel(1);
            l.items[1]=new ItemPose(.4f,0);
            Verify(l,0,false);
            l.SetPcModel(2);
            Verify(l,0,false);
            Near(l.ClearanceCm(1,3),1);
            l.pcFace=2;
            Verify(l,10,false,"Зона мыши и Repka 5 Mini-ITX");
        });
        Test("floor cases track the supporting face, yaw and feet on either side", l => {
            l.pcOnFloor=true;
            foreach(int sign in new[]{-1,1})
            {
                l.items[1]=new ItemPose(sign*.32f,0);
                Expect(l.SetPcModel(2) && l.pcOnFloor,"Mini lost floor");
                Verify(l,0,false);
                Near(l.LegCm(sign),10);
                Expect(float.IsPositiveInfinity(l.ClearanceCm(0,1)) && float.IsPositiveInfinity(l.EdgeCm(1)),
                       "floor case collides with desktop");
                l.pcFace=3;
                Near(l.LegCm(sign),-1);
                Verify(l,18,false,"Mini-ITX и ножка");
                l.items[1].angle=90;
                Near(l.LegCm(sign),-1.5);
                l.pcFace=4;
                Near(l.LegCm(sign),-1);
                l.items[1].angle=0;
                Near(l.LegCm(sign),10);
                Expect(l.SetPcModel(0) && l.pcOnFloor && l.pcFace==0,"tower lost floor");
                Verify(l,0,false);
                Near(l.LegCm(sign),3);
            }
        });
        Test("floor case to Pi finds free space on the desk", l => {
            l.pcOnFloor=true;
            l.items[1]=new ItemPose(1.5f,-.2f,71);
            int id=l.AddExtra("Книга",220,220,30);
            l.Pose(id).x=.47f; l.Pose(id).z=0;
            foreach(int model in new[]{0,2})
            {
                Layout c=l.Copy();
                c.SetPcModel(model);
                Expect(c.SetPcModel(1) && !c.pcOnFloor,"board remained on floor");
                Verify(c,0,false);
                Expect(c.EdgeCm(1)>=0 && c.ClearanceCm(1,id)>=0,"bad placement");
            }
        });
        Test("rotated board dimensions, screen overhang and mouse travel", l => {
            l.size=32;
            Verify(l,3,false);
            l.SetPcModel(1);
            Verify(l,0,false);
            l.items[1]=new ItemPose(.5555f,0);
            Near(l.EdgeCm(1),0);
            l.items[1].angle=90;
            Near(l.EdgeCm(1),1.55);
            l.SetPcModel(2);
            Verify(l,0,false);
            l.pcFace=2;
            l.items[1]=new ItemPose(.5555f,.1f,90);
            Verify(l,2,true,"Mini-ITX");
            Near(l.EdgeCm(1),-11.05);
            l.items[1]=new ItemPose(.30f,.12f);
            Verify(l,0,false);
            Gap(l,3);
            l.pcFace=0;
            Verify(l,3,false,"Mini-ITX");
            l.pcFace=3;
            l.items[1].x=.20f;
            Verify(l,3,false,"Mini-ITX");
            l.SetPcModel(1);
            Verify(l,0,false);
            l.items[1]=new ItemPose(.39f,-.16f);
            Verify(l,10,false,"Зона мыши и Repka Pi 5");
        });
        Test("VESA follows the display, not the table axes, and restores the board pose", l => {
            l.SetPcModel(1);
            l.items[1]=new ItemPose(.49f,.07f,-22);
            Expect(l.SetVesa(75),"mount rejected");
            Near(l.MountSide*100,9);
            Near(l.MountedY*100,25.96875);
            Near(l.MountedPose().x*100,12.5);
            Near(l.MountedPose().z*100,15.4);
            Gap(l,0);
            Expect(float.IsPositiveInfinity(l.EdgeCm(1)) && float.IsPositiveInfinity(l.ClearanceCm(1,3)),
                   "mounted board still occupies the desk");
            l.size=32;
            l.items[0]=new ItemPose(.4f,.12f,90);
            l.yaw=49;
            l.SetVesa(100);
            Near(l.MountSide*100,11.4);
            Near(l.MountedY*100,31.03125);
            ItemPose p=l.MountedPose();
            Near(p.x*100,43.4);
            Near(p.z*100,-.5);
            Expect(p.angle==90,"incorrect attachment angle");
            Verify(l,0,false);
            Gap(l,0);
            Expect(l.SetVesa(0) && l.items[1].x==.49f && l.items[1].z==.07f && l.items[1].angle==-22,
                   "desktop pose not retained");
        });
        Test("VESA contact remains exact through a complete turn of all three screens", l => {
            l.SetPcModel(1);
            l.items[0].x=-.18f;
            l.items[0].z=.10f;
            foreach(int size in new[]{24,27,32})
            foreach(int side in new[]{75,100})
            {
                l.size=size;
                l.SetVesa(side);
                for(int angle=-180; angle<180; angle++)
                {
                    l.items[0].angle=angle;
                    double a=angle*Math.PI/180;
                    ItemPose p=l.MountedPose();
                    double dx=p.x-l.items[0].x, dz=p.z-l.items[0].z;
                    Near((float)((dx*Math.Cos(a)-dz*Math.Sin(a))*100),12.5);
                    Near((float)((dx*Math.Sin(a)+dz*Math.Cos(a))*100),3.4);
                    Result result=l.Check();
                    Expect(result.ok && result.gap==0,"spurious panel conflict at "+angle);
                }
            }
        });
        Test("VESA plate height and size control accessory conflicts", l => {
            l.SetPcModel(1);
            l.SetVesa(75);
            int id=l.AddExtra("Лампа",10,20,210);
            l.Pose(id).x=.165f; l.Pose(id).z=.16f;
            Verify(l,0,false);
            Expect(float.IsPositiveInfinity(l.ClearanceCm(1,id)),"below small mount");
            l.SetVesa(100);
            Verify(l,34,false,"Repka Pi 5");
            Near(l.ClearanceCm(1,id),-2);
            Near(l.ClearanceCm(id,1),-2);
            l.size=27;
            Verify(l,0,false);
            l.SetDimensions(id,10,20,300);
            Verify(l,34,false);
            l.items[0].x=-.1f;
            Verify(l,0,false);
        });
        Test("VESA clears the arm in front view but a swivel can hit the rail", l => {
            l.monitorArm=true;
            l.SetPcModel(1);
            foreach(int side in new[]{75,100})
            {
                l.SetVesa(side);
                foreach(int size in new[]{24,27,32})
                {
                    l.size=size;
                    l.items[0].angle=0;
                    Verify(l,0,false);
                    Gap(l,0);
                    l.items[0].angle=-75;
                    Verify(l,3,false,"кронштейн");
                    Expect(l.ClearanceCm(0,1)<0,"arm penetration missing");
                    l.items[0].angle=30;
                    Verify(l,0,false);
                }
            }
        });
        Test("invalid PC variants cannot be selected, loaded or hidden in a saved board", l => {
            Expect(!l.SetPcModel(-1) && !l.SetPcModel(3) && l.pcModel==0,"invalid model");
            foreach(int face in new[]{-1,6,int.MaxValue})
            {
                var invalid=Layout.NewPlan();
                invalid.pcFace=face;
                Expect(!invalid.IsValid() && !invalid.Copy().IsValid(),"invalid face accepted");
            }
            l.SetPcModel(1);
            l.SetVesa(75);
            Expect(!l.SetVesa(90) && l.pcVesa==75,"invalid VESA pitch");
            Action<Layout>[] edits = {
                x=>x.pcModel=-1, x=>x.pcModel=3, x=>x.pcModel=0, x=>x.pcModel=2,
                x=>x.pcOnFloor=true, x=>x.pcVesa=-75, x=>x.pcVesa=120, x=>x.pcOpen=true, x=>x.pcFace=1,
                x=>x.pcHeightMm=1, x=>x.pcWidthMm=351, x=>x.pcDepthMm=-1,
                x=>x.items[1].angle=float.NaN
            };
            foreach(Action<Layout> edit in edits)
            {
                Layout bad=l.Copy();
                edit(bad);
                Expect(!bad.IsValid() && !bad.Copy().IsValid(),"corrupt board accepted");
            }
        });
        Test("corrupt extra data cannot be loaded", l => {
            l.AddExtra("A",40,50,60);
            Action<Layout>[] edits = {
                x=>x.extras[0]=null, x=>x.extras[0].pose=null,
                x=>x.extras[0].name=null, x=>x.extras[0].width=0,
                x=>x.extras[0].height=1501, x=>x.Pose(5).z=float.NaN,
                x=>x.extras=new Layout.ExtraItem[7]
            };
            foreach (Action<Layout> edit in edits)
            {
                Layout bad=l.Copy();
                edit(bad);
                Expect(!bad.IsValid() && !bad.Copy().IsValid(),"corrupt extra accepted");
            }
        });
        Test("invalid saved data cannot be restored", l => {
            Action<Layout>[] edits = {
                x => x.size = 0, x => x.size = 29, x => x.finish = -1, x => x.finish = 3,
                x => x.yaw = float.PositiveInfinity, x => x.items = null,
                x => x.items = new ItemPose[3], x => x.items = new ItemPose[5],
                x => x.items[1] = null, x => x.items[2].x = float.NaN,
                x => x.items[0].z = float.NegativeInfinity, x => x.items[3].angle = float.NaN,
                x => x.deskWidthMm=999, x => x.mouseDepthMm=-1, x => x.keyboardWidthMm=99999,
                x => x.pcHeightMm=601
            };
            foreach (Action<Layout> edit in edits)
            {
                Layout bad = l.Copy();
                edit(bad);
                Expect(!bad.IsValid() && !bad.Copy().Check().ok, "accepted damaged layout");
            }
        });
        Console.WriteLine("{0} passed, {1} failed", passed, failed);
        return failed == 0 ? 0 : 1;
    }
}
