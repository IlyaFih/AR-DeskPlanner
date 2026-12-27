using System;
using UnityEngine;

namespace DeskPlanner
{
    public static partial class Furniture
    {
        // Layout reference: https://repka-pi.ru/mini_itx, Repka ITX VER 2.0
        // (mini-itx-board.webp and mini-itx-rear-panel.webp). A visual approximation
        // for layout planning. The PCB is 170 mm square; socket overhangs and
        // component heights are estimated from the two complementary views.
        public static void MiniItx(Transform parent, bool open=true)
        {
            var p = new Part();
            p.ItxComputer(open);
            p.Save(parent, "Repka 5 Mini-ITX");
        }

        sealed partial class Part
        {
            const int ItxInk = 0xD4DDD9, ItxPcb = 0x16191D, ItxSocket = 0x30353B;
            const int ItxMetal = 0xB6C0CA, ItxGold = 0xD5A957, ItxDark = 0x090B10;
            const double ItxTop = 3.6;

            // Millimetres from the upper left of the PCB, right and down in the
            // manufacturer's top view. The extra 10 mm on the left is for I/O.
            void ItxBox(double x,double d,double y,double w,double length,double h,int paint,double angle=0)
                => Box((x-80)*.001,y*.001,(d-85)*.001,w*.001,h*.001,length*.001,paint,-angle);

            void ItxDisk(double x,double d,double y,double r,double h,int paint,int n=12)
                => Cylinder((x-80)*.001,y*.001,(d-85)*.001,r*.001,h*.001,paint,n);

            void ItxJack(double x,double d,double y,double r,double h,int paint,int n=12)
                => SideDisk((x-80)*.001,y*.001,(d-85)*.001,r*.001,h*.001,paint,n);

            // Flat silk and copper traces use just a single face per segment.
            void ItxLine(double x,double d,double endX,double endD,double thickness,
                         int paint=ItxInk,double y=3.68)
            {
                double dx=endX-x, dd=endD-d;
                Begin(((endX+x)*.5-80)*.001,y*.001,((endD+d)*.5-85)*.001,paint,-Math.Atan2(dd,dx));
                Face(Vector3.zero,Vector3.right*(float)(Math.Sqrt(dx*dx+dd*dd)*.0005),
                     Vector3.forward*(float)(thickness*.0005),Vector3.up);
            }

            void ItxBoardSurface()
            {
                // Three bands leave a square for each through-hole. Fill between
                // the round drill and square edges and give each bore a gold lip.
                void Slab(double left,double end,double from,double to)
                    => ItxBox((left+end)*.5,(from+to)*.5,2.8,end-left,to-from,1.6,ItxPcb);
                Slab(0,170,0,2.5);
                Slab(0,170,10.5,159.5);
                Slab(0,170,167.5,170);
                for (int j=0;j<2;j++)
                {
                    double d=j==0?6.5:163.5, a=j==0?33.5:9.5;
                    Slab(0,a-4,d-4,d+4);
                    Slab(a+4,161,d-4,d+4);
                    Slab(169,170,d-4,d+4);
                    foreach(double x in new[]{a,165})
                    {
                        Begin((x-80)*.001,0,(d-85)*.001,ItxPcb);
                        for (int i=0;i<16;i++)
                        {
                            float t=i*Mathf.PI/8, s=(i+1)*Mathf.PI/8;
                            Vector3 v=new Vector3(Mathf.Cos(t),0,Mathf.Sin(t));
                            Vector3 w=new Vector3(Mathf.Cos(s),0,Mathf.Sin(s));
                            Vector3 a1=v*(.004f/Mathf.Max(Mathf.Abs(v.x),Mathf.Abs(v.z)));
                            Vector3 b1=w*(.004f/Mathf.Max(Mathf.Abs(w.x),Mathf.Abs(w.z)));
                            Vector3 a2=v*.00325f,b2=w*.00325f, a3=v*.00165f,b3=w*.00165f;
                            Vector3 top=Vector3.up*.0036f, bot=Vector3.up*.002f;
                            void Band(Vector3 p0,Vector3 p1,Vector3 p2,Vector3 p3,Vector3 n,Color32 tint)
                            {
                                color=tint;
                                int k=Vertex(p0,n);
                                Vertex(p1,n);Vertex(p2,n);Vertex(p3,n);
                                Triangle(k,k+1,k+2);Triangle(k,k+2,k+3);
                            }
                            var pcb=new Color32(22,25,29,255);
                            var brass=new Color32(210,186,123,255);
                            Band(a1+top,a2+top,b2+top,b1+top,Vector3.up,pcb);
                            Band(a2+top,a3+top,b3+top,b2+top,Vector3.up,brass);
                            Band(a3+bot,a1+bot,b1+bot,b3+bot,Vector3.down,pcb);
                            Band(a3+top,a3+bot,b3+bot,b3+top,-(v+w).normalized,brass);
                        }
                    }
                }
                // Rest the bare module on four insulators, clear of the solder joints.
                foreach (double x in new[]{19d,153})
                    foreach (double d in new[]{7d,162})
                        ItxDisk(x,d,1,3,2,ItxSocket);
            }

            void ItxFan()
            {
                const double cx=82, cd=60.5;
                ItxBox(cx,cd,10,86,86,4,0x44484D);
                ItxBox(cx,cd,7,26,26,2,ItxMetal);
                ItxBox(cx,cd,4.8,25,25,2.4,0x292E30);
                // The diagonal fins follow the metal base. Stop each rib
                // short of the screw heads in the corners of the heatsink.
                for (int i=0;i<23;i++)
                {
                    double offset=(i-11)*3.05;
                    double run=offset>27 || offset< -27?73:84;
                    ItxBox(cx+offset,cd,14.4,1.05,run,5.1,0x858C93,-.22);
                }
                foreach (int i in Sides) foreach(int j in Sides)
                {
                    double x=cx+38*i,d=cd+38*j;
                    ItxDisk(x,d,15,4.1,6,0x73787E,16);
                    ItxDisk(x,d,18,3.8,1,0xB4B8B8,16);
                    ItxBox(x,d,18.55,5.8,1,.12,Steel);
                    ItxBox(x,d,18.55,1,5.8,.12,Steel);
                }
                ItxDisk(cx,cd,18,39,2,0x21242C,48);
                ItxDisk(cx,cd,19,37.7,1,0x12161B,48);
                // Eleven swept, pitched blades. A strip on each face preserves
                // the changing highlights as the user turns the board around.
                const int blades=11, slices=5, steps=3;
                for(int blade=0;blade<blades;blade++)
                {
                    Begin((cx-80)*.001,0,(cd-85)*.001,0x8B939A);
                    Vector3 Surface(float r,float u)
                    {
                        float angle=(float)(2*Math.PI*blade/blades)+.19f*r+(.21f+.18f*r)*u;
                        float length=(12+26*r-1.6f*r*u*u)*.001f;
                        float y=24.2f+(u-.5f)*(3.1f+3.1f*r)+r*1.1f;
                        return new Vector3(length*Mathf.Cos(angle),y*.001f,length*Mathf.Sin(angle));
                    }
                    int start=vertices.Count;
                    for(int i=0;i<=slices;i++)
                        for(int j=0;j<=steps;j++)
                        {
                            float r=(float)i/slices,u=(float)j/steps;
                            Vector3 v=Surface(r,u);
                            Vector3 n=Vector3.Cross(Surface(r,u+.01f)-v,Surface(r+.01f,u)-v);
                            n=(n*1e8f).normalized;
                            byte shade=(byte)(87+66*r+17*u);
                            color=new Color32(shade,(byte)(shade+5),(byte)(shade+13),255);
                            Vertex(v,n);
                            Vertex(v-Vector3.up*.00075f,-n);
                        }
                    int stride=2*(steps+1);
                    for (int i=0;i<slices;i++)
                        for (int j=0;j<steps;j++)
                        {
                            int a=start+i*stride+j*2,b=a+stride;
                            Triangle(a,a+2,b); Triangle(b,a+2,b+2);
                            Triangle(a+1,b+1,a+3); Triangle(b+1,b+3,a+3);
                            if(j==0){Triangle(a,b,a+1);Triangle(a+1,b,b+1);}
                            if(j==steps-1){Triangle(a+2,a+3,b+2);Triangle(a+3,b+3,b+2);}
                            if(i==slices-1){Triangle(b,b+2,b+1);Triangle(b+1,b+2,b+3);}
                        }
                }
                ItxDisk(cx,cd,24,13.8,10,0x686D73,40);
                ItxDisk(cx,cd,29.3,13.25,.85,0xA5ADB7,40);
            }

            // The rear cutouts face left in the overhead view. Metal housings,
            // recessed sockets and contacts share the board's single mesh.
            void ItxIo()
            {
                const int white=0xE2E4E7, amber=0xEB8831;
                // 12 V barrel jack
                ItxBox(4.5,6.8,8.7,15,10.3,10.2,0xA7B3BF);
                ItxJack(-3.1,6.8,8.7,3.8,.35,ItxDark,16);
                ItxJack(-3.25,6.8,8.7,1.1,.4,ItxMetal);
                // Stacked HDMI outputs and a vertical input
                ItxBox(6,22.9,13.2,18,19.5,19.2,ItxMetal);
                ItxBox(8.5,22.9,11.8,15.5,20,16.4,0x474C54);
                ItxBox(9,41.4,12.3,24,7.5,17.4,0x8999A6);
                foreach (double y in new[]{7.9,18.3})
                {
                    ItxBox(-3.1,22.9,y,.35,15.6,6.1,0x798188);
                    ItxBox(-3.26,22.9,y,.36,14.4,4.9,ItxDark);
                    ItxBox(-3.51,22.9,y+.5,.28,10.7,1.25,0x7B807F);
                    ItxBox(-3.67,22.9,y+.52,.16,9.7,.32,ItxGold);
                }
                ItxBox(-3.1,41.4,12.3,.5,5.6,15.3,ItxMetal);
                ItxBox(-3.4,41.4,12.3,.23,4.8,14.4,ItxDark);
                ItxBox(-3.5,41.2,12.3,.28,1.2,10.6,0x87949D);
                // VGA with its staggered 3 x 5 receptacle and two jackposts
                ItxBox(7,64,9.9,15,31,12.6,ItxSocket);
                ItxBox(-1.1,64,9.9,1.6,30.7,12.8,white);
                ItxBox(-4.7,64,9.9,5.8,17.7,10.6,ItxMetal);
                ItxBox(-7.65,64,9.9,.35,15.7,8.8,0x4F555C);
                for(int row=0;row<3;row++)
                    for(int i=0;i<5;i++)
                        ItxJack(-7.85,58.4+i*2.6+(row%2)*1.3,7.55+row*2.35,.61,.14,ItxDark,7);
                foreach (int side in Sides)
                {
                    double d=64+side*12.5;
                    ItxJack(-4.5,d,9.9,2.95,6.85,ItxMetal,6);
                    ItxJack(-8,d,9.9,1,.2,ItxDark,8);
                    ItxBox(6,d,16.26,9.2,4.7,.32,ItxMetal);
                    ItxDisk(4,d,16.5,1.1,.3,ItxDark,10);
                }
                foreach (double d in new[]{93d,114})
                {
                    ItxBox(6.6,d,11.7,19.2,14.4,16.2,ItxMetal);
                    ItxBox(2.4,d,11.8,11.5,14.1,15.8,0xBFC4C8);
                    foreach (double h in new[]{7.7,15.8})
                    {
                        ItxBox(-3.2,d,h,.62,12.9,6.7,ItxDark);
                        ItxBox(-3.6,d,h+1,.26,11.7,2.3,amber);
                        for (int i=0;i<4;i++)
                            ItxBox(-3.76,d-3.75+i*2.5,h+.3,.1,1.05,.65,ItxGold);
                    }
                    foreach (int side in Sides)
                    {
                        ItxBox(2.5,d+side*3,19.95,7.1,1.7,.35,0x69757B);
                        ItxBox(2,d+side*3,20.05,5.7,1.05,.27,amber);
                    }
                }
                // Shielded Ethernet connector and two LED windows
                ItxBox(8.8,132,11.2,23.4,17.4,15.2,ItxSocket);
                ItxBox(5.8,132,11.4,17.6,16.2,15.6,ItxMetal);
                ItxBox(-3.1,132,12,.45,13,9.2,ItxDark);
                ItxBox(-3.3,132,7,.25,5.8,3,ItxDark);
                for(int i=0;i<8;i++) ItxBox(-3.38,128.5+i,15.3,.18,.42,2,ItxGold);
                ItxBox(-3.25,126.2,6,.6,2.9,2,0x369867);
                ItxBox(-3.25,137.8,6,.6,2.9,2,0xF5C644);
                ItxBox(7,150,16.8,18,15.3,26.4,0xE0E2DD);
                ItxBox(3.2,150,17.3,9.6,15.55,24.5,0xCFD2CE);
                foreach(int i in Sides)
                {
                    double y=17+i*6.2;
                    ItxJack(-5.4,150,y,4.1,7.2,ItxSocket,18);
                    ItxJack(-8.55,150,y,3.65,2.6,i>0?0xE06973:0x80C67F,18);
                    ItxJack(-9.85,150,y,2.25,.30,ItxDark);
                }
            }

            void ItxHeader(double x,double d,int n,int rows,double pitch,bool across,int plastic,
                           double depth=5,bool plug=false)
            {
                double w=(across?n:rows)*pitch+1.6,l=(across?rows:n)*pitch+1.6;
                ItxBox(x,d,ItxTop+depth/2,w,l,depth,plastic);
                if (!plug) ItxBox(x,d,ItxTop+depth,w-1.6,l-1.6,.25,ItxDark);
                for(int i=0;i<n;i++) for(int j=0;j<rows;j++)
                {
                    double a=(i-.5*(n-1))*pitch,b=(j-.5*(rows-1))*pitch;
                    double px=x+(across?a:b),pd=d+(across?b:a);
                    if (plug)
                    {
                        ItxBox(px,pd,ItxTop+depth,pitch*.85,pitch*.85,.35,0x646978);
                        ItxBox(px,pd,ItxTop+depth+.21,pitch*.64,pitch*.64,.22,ItxSocket);
                    }
                    ItxBox(px,pd,ItxTop+depth+.34,.64,.64,plug ? .36 : 1.75,ItxGold);
                }
            }

            void ItxSlots()
            {
                // ATX 24-pin power, rear fan, battery clip
                ItxHeader(133,6,12,2,4.16,true,0xDCE0E8,11.6,true);
                ItxBox(133,11.35,12.8,12,1.7,2.2,ItxMetal);
                ItxHeader(137,38,4,1,2.54,false,ItxInk);
                ItxBox(159,43,5.6,16,19,4,0x805B40);
                ItxDisk(159,39,5.7,8.1,4,0x805B40,22);
                ItxDisk(159,41,7.64,6.7,.7,0x503829,22);
                ItxBox(159,41,8.1,3.7,10,.5,0xE7BA70);
                ItxBox(159,49.5,8,7.5,1.6,1,0xE7BA70);
                foreach (int i in Sides) ItxBox(159+4*i,49,8.25,1.4,6,.55,ItxGold);
                // Two SATA data and associated power connectors
                foreach (double d in new[]{114d,132})
                {
                    ItxBox(157,d,7.1,8,16,7,0x8072BE);
                    ItxBox(157,d,10.65,4.1,13,.4,0x282033);
                    ItxBox(156,d,11.1,1.1,11,1.05,0x9F99E5);
                    ItxBox(157,d+5,11.1,2.8,1,1.05,0x9F99E5);
                    ItxHeader(165,d-1.5,4,1,2.54,false,0xE5E9ED);
                }
                // Camera/display flex connectors
                foreach (double d in new[]{77d,98})
                {
                    ItxBox(27,d,4.9,4,16,2.6,0xACBCC6);
                    ItxBox(25.7,d,6.54,1.4,16,.8,ItxSocket);
                    for(int k=0;k<12;k++) ItxLine(23.8,d-6.1+k*1.1,25.3,d-6.1+k*1.1,.44,ItxGold);
                }
                ItxHeader(44,118,5,2,3.5,false,0x4A4D50);
                ItxHeader(54,118,5,2,3.5,false,0x4A4D50);
                ItxHeader(116,166,5,2,2.54,true,ItxSocket,2.5);
                ItxHeader(131,166,5,2,2.54,true,ItxSocket,2.5);
                ItxHeader(148,166,10,2,2.05,true,0xAEC1DE,6.5);
                ItxHeader(165,149,5,2,2.54,false,ItxSocket,2.5);
                // M.2 M-key 2230/2242/2260/2280 and E-key 2230.
                for (int i=0;i<2;i++)
                {
                    int x=i==0?38:118,d=i==0?141:118;
                    foreach (int sign in Sides)
                        ItxLine(x,d+sign*11,148,d+sign*11,.28,0xB2B4AB);
                    ItxLine(148,d-11,148,d+11,.28,0xB2B4AB);
                    ItxBox(x,d,5.35,8.5,22,3.5,ItxSocket);
                    ItxBox(x+2.6,d,7.17,2,21,.4,0x606468);
                    for (int k=0;k<20;k++)
                        ItxLine(x-5.7,d-9.5+k,x-4.25,d-9.5+k,.55,ItxGold);
                    foreach (int length in i==0?new[]{30,42,60,80}:new[]{30})
                    {
                        double centerX=x+length;
                        ItxDisk(centerX,d,3.95,2.12,.7,0xC59866);
                        ItxDisk(centerX,d,4.36,1.65,.23,ItxDark);
                    }
                }
                // PCIe slot, including its off-centre key and contacts
                ItxBox(61,163,9,40,9,10.8,0xB8C0BF);
                ItxBox(61,163,14.5,37,3,.4,ItxDark);
                for(int i=0;i<27;i++)
                    ItxLine(44+i*1.3,161.7,44+i*1.3,162.6,.48,ItxGold,14.75);
                ItxBox(61.5,163,14.72,4.5,5,.3,0xB8C0BF);
                ItxBox(91,165,5,6,3,2.8,ItxGold);
                ItxDisk(91,165,6.6,1.38,.55,0xE84395);
            }

            void ItxChip(double x,double d,double w,double length,int count)
            {
                ItxBox(x,d,4.5,w,length,1.8,0x353639);
                for (int i=0;i<count;i++)
                {
                    double y=d+length*((i+.5)/count-.5);
                    foreach (int side in Sides)
                        ItxLine(x+side*w*.5,y,x+side*(w*.5+1.25),y,.57,0xAB9882);
                }
            }

            void ItxComponents()
            {
                // Thin dark trace bundles in the open areas of the PCB.
                for (int i=0;i<8;i++)
                {
                    double dx=i*.85;
                    ItxLine(82+dx,105,82+dx,115+.3*i,.28,0x343032);
                    ItxLine(82+dx,115+.3*i,68+dx,129+.3*i,.28,0x343032);
                    ItxLine(131+dx,66,131+dx,94+.33*i,.28,0x323331);
                    ItxLine(131+dx,94+.33*i,116+dx,109+.33*i,.28,0x323331);
                    ItxLine(39,44+dx,28,33+dx,.28,0x313431);
                    ItxLine(29+.4*i,84,38+.4*i,93,.25,0x333333);
                }
                // Controller ICs and voltage conversion
                ItxChip(53,7.5,12,12,9);
                ItxChip(22,120,5,5,5);
                ItxChip(26,147,4,4,4);
                ItxChip(66,121,5,10,8);
                ItxChip(66,110,5,3.8,3);
                ItxChip(78,109,4,4,4);
                ItxChip(99,121,6.8,6.8,5);
                ItxChip(102,146,4,4,4);
                ItxChip(144,83,4.5,4.5,4);
                ItxChip(144,94,5,5,4);
                ItxChip(32,32,3,3,3);
                ItxChip(27,25,3,3,3);
                ItxChip(33,112,4,4,4);
                ItxChip(33,161,5,5,4);
                ItxChip(139,25,4,4,3);
                ItxChip(138,15,4,3,3);
                ItxChip(104,161,6,6,5);
                foreach(var xy in new[]{ (24,6),(144,65),(162,19),(161,89),(156,99),(165,99) })
                {
                    ItxDisk(xy.Item1,xy.Item2,6.85,3.6,6.5,0x434449,14);
                    ItxDisk(xy.Item1,xy.Item2,10.17,3.27,.25,0xD4D1BF,14);
                    ItxBox(xy.Item1-1.6,xy.Item2,10.32,.56,4.8,.12,0x616664);
                }
                foreach (var xy in new[]{ (144,57),(162,80) })
                {
                    ItxBox(xy.Item1,xy.Item2,5,8,6,2,0x886E4D);
                    ItxBox(xy.Item1,xy.Item2,7.5,6.7,6.7,4.5,0x434346);
                }
                // Groups of SMD components, tinned ends and witness marks
                foreach(var xy in new[]{ (16,10),(28,13),(37,4),(30,48),(36,90),(22,157),(35,127),
                          (36,153),(83,111),(94,113),(96,157),(130,54),(131,67),(129,94),(149,20),
                          (149,91),(145,11),(148,74),(157,56),(114,157),(131,157),(32,76),(22,57) })
                {
                    for (int j=0;j<4;j++)
                    {
                        double x=xy.Item1+(j%2)*2.5,d=xy.Item2+(j/2)*1.8;
                        ItxBox(x,d,4,1.86,.95,.8,0x877051);
                        foreach (int side in Sides)
                            ItxLine(x+side*.52,d,x+side*.93,d,.95,ItxMetal,4.43);
                    }
                }
            }

            void ItxMark()
            {
                // The manufacturer's small white silkscreen, drawn as paths
                // instead of a texture or renderer per glyph.
                void Path(params double[] pts)
                {
                    for (int i=2;i<pts.Length;i+=2)
                        ItxLine(pts[i-2],pts[i-1],pts[i],pts[i+1],.28);
                }
                Path(77,6.2,77,3.2,78.5,3.2,79,3.7,79,4.3,78.5,4.8,77,4.8);
                Path(78,4.8,79.1,6.2);
                Path(81.8,6.2,80.1,6.2,80.1,3.2,81.8,3.2);
                Path(80.1,4.7,81.6,4.7);
                Path(83,6.2,83,3.2,84.6,3.2,85,3.7,85,4.4,84.6,4.9,83,4.9);
                Path(86,6.2,86,3.2);
                Path(88,3.2,86,4.9,88.1,6.2);
                Path(89,6.2,90,3.2,90.4,3.2,91.4,6.2);
                Path(89.4,5.1,91,5.1);
                Path(93.7,6.2,93.7,3.2);
                Path(94.6,3.2,96.9,3.2);
                Path(95.75,3.2,95.75,6.2);
                Path(97.65,3.2,99.6,6.2);
                Path(97.65,6.2,99.6,3.2);
                Path(103,10.5,103.9,9.3,102.8,7.9,102.7,6.1,103.8,5.3,105.6,5.2,107,6,
                     107.2,7.8,106.3,9.2,104.9,10.1,103,10.5);
                Path(105.4,5.3,103.7,3.2,104,2.4,104.9,2.7,105.4,5.3,106,2.8,
                     107.5,1.6,108.7,1.7,108.2,2.6,106.6,3.7,105.4,5.3);
                Path(105.4,5.3,108.2,3.9,109.4,4.6,108.8,5.4,105.4,5.3);
            }

            // The open enclosure follows mini-itx-in-case.webp. Millimetres
            // from the rear left corner, including feet and thumbscrews.
            const int ItxPaint=0x20262D, ItxFrame=0x333C46, ItxRail=0x444E57;

            static Vector3 ItxPoint(double x,double d,double y)
                => new Vector3((float)(x-155),(float)y,(float)(150-d))*.001f;

            void ItxPanel(double x0,double x1,double d0,double d1,double bottom,double top,int paint)
                => Box(((x0+x1)*.5-155)*.001,(top+bottom)*.0005,((d0+d1)*.5-150)*.001,
                       (x1-x0)*.001,(top-bottom)*.001,(d1-d0)*.001,paint);

            void ItxScrew(double x,double d,double y,bool bright=false)
            {
                ItxDisk(x-75,d-65,y+.3,3.35,.72,ItxDark);
                ItxDisk(x-75,d-65,y+1,2.52,1.3,bright?ItxMetal:ItxRail);
                ItxPanel(x-1.6,x+1.6,d-.36,d+.36,y+1.62,y+1.78,ItxDark);
                ItxPanel(x-.36,x+.36,d-1.6,d+1.6,y+1.62,y+1.76,ItxDark);
            }

            void ItxCase()
            {
                // Stamped steel floor and folded upper lip. A continuous cutout
                // in the left wall exposes the complete I/O row at true scale.
                ItxPanel(13,302,4,292,4,6,ItxPaint);
                ItxPanel(12,302,3,6,4,77,ItxPaint);
                ItxPanel(12,302,289,292,4,77,ItxPaint);
                ItxPanel(12,15,4,289,4,13,ItxPaint);
                ItxPanel(12,15,4,289,42,77,ItxPaint);
                ItxPanel(12,15,5,17,13,42,ItxPaint);
                ItxPanel(12,15,178,289,13,42,ItxPaint);
                ItxPanel(10,281,0,13,75,78,ItxFrame);
                ItxPanel(10,281,280,292,75,78,ItxFrame);
                ItxPanel(10,22,4,289,75,78,ItxFrame);
                ItxPanel(21,22,13,280,71,75,ItxRail);
                ItxPanel(22,281,12,13,71,75,ItxRail);
                ItxPanel(22,281,280,281,71,75,ItxPaint);
                foreach(int d in new[]{40,94,146,197,250})
                {
                    ItxPanel(13,17,d-5,d+5,78,78.4,ItxDark);
                    ItxPanel(13,14,d-5,d+5,78.4,78.6,ItxMetal);
                }
                foreach(int x in new[]{47,86,199,237})
                {
                    ItxPanel(x-9,x+9,4,6,78,78.5,ItxDark);
                    ItxPanel(x-8,x+8,4,4.7,78.5,78.7,ItxMetal);
                }
                foreach(int d in new[]{65,225})
                {
                    ItxJack(-65,d-65,52,2.5,6,ItxRail);
                    ItxJack(-71,d-65,52,4,8,ItxPaint,18);
                    ItxJack(-74.7,d-65,52,3,.6,ItxSocket);
                }
                // Vented front fascia, end caps, lower stabilisers.
                ItxPanel(274,278,5,290,5,77,ItxPaint);
                ItxPanel(278,305,4,291,5,75,ItxSocket);
                ItxPanel(278,308,3,41,4,80,ItxPaint);
                ItxPanel(278,308,249,292,4,80,ItxPaint);
                ItxPanel(277,297,40,250,74,78.5,ItxPaint);
                ItxPanel(297,306,39,251,73,76,ItxDark);
                for (int i=0;i<52;i++)
                {
                    double d=41+i*4;
                    ItxPanel(297.5,306,d,d+1.35,76,77.4,ItxFrame);
                    ItxPanel(305,307,d,d+1.35,9,76,ItxFrame);
                }
                for (int i=1;i<4;i++) ItxPanel(297+i*2,297.8+i*2,40,250,76.8,77.5,ItxFrame);
                for (int i=0;i<9;i++) ItxPanel(306,307,40,250,10+i*8,11+i*8,ItxFrame);
                foreach(int x in new[]{10,269})
                {
                    foreach(int d in new[]{4,274}) ItxPanel(x,x+36,d,d+16,0,4,ItxDark);
                    ItxPanel(x,x+41,288,300,0,78.6,ItxPaint);
                    ItxPanel(x+3,x+38,299,300,5,71,0x151A21);
                }
                foreach(int x in new[]{18,252,268}) ItxScrew(x,9,78);
                foreach(int x in new[]{205,246,264}) ItxScrew(x,285,78);
                // Raised bosses supporting the board and a button cell in its clip.
                for (int row=0;row<2;row++)
                    foreach (double x in new[]{row==0?50.5:26.5,182})
                    {
                        double d=row==0?23.5:180.5;
                        ItxDisk(x-75,d-65,9,3.2,6,ItxGold,6);
                        ItxScrew(x,d,13.6,true);
                    }
                ItxDisk(101,-7,18.55,8.4,1.9,ItxMetal,24);
                ItxDisk(101,-7,19.5,7.65,.3,0x52606C,24);
                ItxPanel(174,178,55.6,56.3,19.66,19.8,ItxInk);
                ItxPanel(175.65,176.35,54,58,19.66,19.8,ItxInk);
                ItxPanel(170.5,181.5,60,61,19.66,19.8,ItxInk);
                for(int i=0;i<3;i++) ItxPanel(21,163,197+i*9,199+i*9,6,6.6,0x171C22);
            }

            void ItxBay()
            {
                // Tall drive bridge with rolled edges and an open cable window.
                ItxPanel(189,192,12,282,62,75,ItxPaint);
                ItxPanel(189,192,55,111,6,62,ItxPaint);
                ItxPanel(189,192,262,282,6,62,ItxPaint);
                ItxPanel(258,261,12,282,6,75,ItxPaint);
                ItxPanel(189,261,12,134,72,76,ItxFrame);
                ItxPanel(189,261,182,282,72,76,ItxFrame);
                ItxPanel(189,205,134,182,72,76,ItxFrame);
                ItxPanel(244,261,134,182,72,76,ItxFrame);
                ItxPanel(205,244,134,182,45,46,ItxDark);
                foreach(int d in new[]{47,196})
                {
                    ItxPanel(200,250,d,d+70,76,77,ItxDark);
                    ItxPanel(201,249,d+1,d+69,77,78.5,0x2C333B);
                    ItxPanel(202,249,d+1,d+2,78.5,78.74,ItxRail);
                }
                foreach(int d in new[]{40,120,191,271})
                {
                    ItxScrew(195,d,76); ItxScrew(255,d,76);
                }
                foreach(int d in new[]{27,126})
                {
                    ItxPanel(218,231,d-2.5,d+2.5,76,76.6,ItxDark);
                    ItxPanel(219,230,d-1,d+1,76.6,76.9,d<80?0x86AABB:0x9E9888);
                }
                foreach(int d in new[]{20,65,112,157,200,242})
                {
                    ItxPanel(261,274,d,d+15,69,72,ItxFrame);
                    ItxPanel(265,268,d+2,d+13,72,72.7,ItxDark);
                }
                ItxPanel(206,221,134,154,50,68,ItxSocket);
                ItxPanel(207,227,170,182,50,69,ItxSocket);
                ItxPanel(225,243,135,143,50,70,ItxPaint);
                ItxPanel(229,243,160,182,50,68,ItxPaint);
                ItxPanel(230,242,167,169,68,69,ItxRail);
            }

            void ItxPower()
            {
                // Compact silver PSU, slotted cover and folded sheet-metal joint.
                ItxPanel(16,164,225,288,6,54,0x929DA6);
                ItxPanel(17,165,225,288,54,55,0xB4C0C7);
                ItxPanel(17,165,224,225,15,54,0xBAC3C2);
                ItxPanel(17,165,223.7,225,14,15,0x545F69);
                ItxPanel(19,96,226,286,55,55.35,0xE2E9EC);
                ItxPanel(151,161,228,247,55,55.35,ItxInk);
                for(int i=0;i<11;i++)
                    ItxPanel(153,159,230+i*1.35,230.45+i*1.35,55.35,55.56,ItxSocket);
                for(int i=0;i<3;i++)
                    for(int j=0;j<15;j++)
                    {
                        double x=100+i*17,d=228+j*3.7;
                        ItxPanel(x,x+13,d,d+1.55,55,55.3,0x4A5964);
                        ItxPanel(x,x+13,d+1.5,d+2,55,55.5,0xD6DDDE);
                    }
                ItxPanel(136,144,223.5,224.1,18,31,ItxGold);
                ItxPanel(118,138,226,228,6,10,ItxDark);
                ItxScrew(159,283,55,true);
                ItxScrew(22,230,55.4,true);
                ItxPanel(10,12,241,281,19,44,ItxDark);
                ItxPanel(9.5,10,246,276,24,39,ItxSocket);
                foreach(int d in new[]{250,261,272}) ItxPanel(8,10,d,d+1.5,27,35,ItxMetal);
            }

            void ItxHarness()
            {
                // DC rail harness, run under the bridge and through the openings.
                Vector3 P(double x,double d,double y)=>ItxPoint(x,d,y);
                int[] insulation={0xE79736,0xF9D060,0x9B392E,0xEDCA69,0x9D3A39,0x242B35,0xE4DFC7};
                int[] leads={0x2C3540,0xCC7337,0xDBCBB4};
                for(int i=0;i<7;i++)
                {
                    double x=129+i*6.6;
                    Cable(insulation[i],1.45f,1.45f,
                        P(x,23,24),P(x+1.5,23,30),P(156+i*3.1,28,34+i*.52),
                        P(177,31+i*1.35,34+i*.45),P(196,33+i*1.35,32+i*.45));
                    Cable(insulation[(i+2)%7],1.44f,1.44f,
                        P(x,28,24),P(x+1.8,28,30),P(158+i*3,32,31+i*.6),
                        P(177,34+i*1.35,30+i*.48),P(196,34+i*1.35,29+i*.48));
                    Cable(insulation[(i+1)%7],1.4f,1.4f,
                        P(163,244,27+i*3),P(171,239,29+i*2.8),P(181,235+i*2,35+i*1.4),
                        P(186,239+i*2,40+i*1.6),P(197,235+i*2,42+i*1.6));
                }
                Cable(0x282E37,8.2f,6.6f,P(173,35,34),P(178,36,34),P(181,36,34));
                Cable(ItxDark,8.8f,7.8f,P(180,240,41),P(183,242,42),P(185,243,43));
                Cable(ItxSocket,8.6f,7.4f,P(186,37,33),P(212,40,31),P(230,107,21),
                        P(222,208,19),P(215,237,36),P(192,241,47));
                for (int i=0;i<4;i++)
                {
                    int tint=insulation[(2*i+1)%7];
                    Cable(tint,1.38f,1.38f,
                        P(208+i*3,149,58),P(208+i*3,157,60+i*.6),
                        P(211+i*3,165,61+i*.52),P(211+i*3,173,60));
                    Cable(tint,1.29f,1.29f,
                        P(217+i*2,156,56),P(226+i*2,153,58+i),P(234+i*2,147,58+i),P(235+i*2,141,56));
                }
                // Signal cables, SATA and fan lead.
                for (int i=0;i<2;i++)
                {
                    double d=131+i*18;
                    Cable(ItxDark,4.7f,1.8f,P(174,d,24),P(175,d,32),P(182,d+7,36),
                        P(189,d+11,34),P(212,d+16,31));
                }
                for(int i=0;i<3;i++)
                    Cable(leads[i],.67f,.67f,P(129,43+i*1.4,28),P(143,41+i*1.4,33),
                        P(150,47+i*1.4,31),P(154,53+i*1.5,19));
                // Front-panel leads and three black cable ties.
                for(int i=0;i<6;i++)
                    Cable(i%2==0?0x2A313C:0x11161E,1.3f,1.3f,
                        P(127+i*6,183,17),P(133+i*6,187,24),P(157+i*2.7,189,25+i),
                        P(176,189+i*2,27),P(194,197+i*2,26));
                Cable(ItxDark,6,6,P(147,188,24),P(150,188,24),P(152,188,24));
                Cable(ItxFrame,7,5.6f,P(166,191.5,27),P(170,192,27),P(173,192.5,27));
                Cable(ItxDark,7,5,P(179,195,27),P(182,196,27),P(184,197,27));

                // Wide, striped grey ribbon to the auxiliary rear bracket.
                for (int i=0;i<11;i++)
                {
                    double d=130+i*1.4;
                    int stripe=i==0?0x9E4855:(i%2==0?0xACBFCB:0x8B9FAF);
                    Cable(stripe,.88f,.72f,P(61,d,20),P(56,d,30),P(46,d,33),P(40+i*1.3,154,30),
                        P(39+i*1.3,183,26),P(37+i*1.3,211,21),P(28,212-i*1.2,17),P(14,206-i*1.15,16));
                }
                ItxPanel(37,54,190,192.8,22,27,ItxDark);
                ItxPanel(15,26,191,217,9,23,ItxSocket);
            }

            void ItxCover()
            {
                // A removable steel side with real parallel slots cut across
                // the CPU intake. The ribs have a narrow silver leading edge.
                const int cover=0x323C46;
                ItxPanel(10,277,1,16,78,79.8,cover);
                ItxPanel(10,277,140,291,78,79.8,cover);
                ItxPanel(10,37,16,140,78,79.8,cover);
                ItxPanel(161,277,16,140,78,79.8,cover);
                for(int i=0;i<31;i++)
                {
                    double d=16+i*4;
                    double z=d+2-78;
                    double half=Math.Sqrt(Math.Max(0,59*59-z*z));
                    if (half==0) ItxPanel(37,161,d,d+4,78,79.8,cover);
                    else
                    {
                        ItxPanel(37,99-half,d,d+4,78,79.8,cover);
                        ItxPanel(99+half,161,d,d+4,78,79.8,cover);
                        ItxPanel(99-half,99+half,d,d+1.9,78,79.8,cover);
                        ItxPanel(99-half,99+half,d+1.4,d+1.9,79.8,79.96,ItxRail);
                    }
                }
                // Separate air inlet above the power supply.
                ItxPanel(34,151,234,267,79.8,79.84,ItxDark);
                for (int i=0;i<27;i++)
                    ItxPanel(35+4.3*i,37+4.3*i,234,267,79.84,79.98,cover);
                ItxPanel(233,255,255,257,79.8,80,ItxMetal);
                ItxPanel(256,262,255,257,79.8,80,Teal);
                foreach(int x in new[]{18,269}) foreach (int d in new[]{10,282})
                {
                    ItxDisk(x-75,d-65,79.88,3.8,.18,ItxDark);
                    ItxDisk(x-75,d-65,79.95,2.4,.09,ItxMetal);
                    ItxPanel(x-1.6,x+1.6,d-.35,d+.35,79.97,80,ItxDark);
                }
            }

            void ItxFront()
            {
                // Front fascia, status ring, two USB sockets and audio jack.
                ItxPanel(308,309,6,37,9,71,0x29343F);
                ItxJack(234.1,-43,40,9,.45,ItxDark,28);
                ItxJack(234.4,-43,40,7.4,.45,Glow,28);
                ItxJack(234.7,-43,40,5.9,.55,ItxFrame,28);
                ItxPanel(309.92,310,19,23,39.6,40.4,ItxInk);
                ItxPanel(307,308,46,49,26,54,Glow);
                ItxPanel(308,309,253,283,8,71,ItxFrame);
                foreach(int d in new[]{262,275})
                {
                    ItxPanel(309,309.5,d-4,d+4,28,44,ItxMetal);
                    ItxPanel(309.5,309.7,d-3.4,d+3.4,28.6,43.4,ItxDark);
                    ItxPanel(309.7,310,d-1.9,d-.3,30,42,0x5893C2);
                }
                ItxJack(234.3,203,57,4,.65,ItxMetal);
                ItxJack(234.7,203,57,2.6,.5,ItxDark);
            }

            public void ItxComputer(bool open)
            {
                ItxBoard();
                // PCB origin (17,17) in a 310 x 300 mm case. Base stands on
                // four 6 mm bosses, the rear sockets emerge on the left.
                var offset=new Vector3(-.058f,.010f,.048f);
                for (int i=0;i<vertices.Count;i++) vertices[i]+=offset;
                ItxCase();
                ItxPower();
                ItxBay();
                if(open) ItxHarness();
                else ItxCover();
                ItxFront();

                // Bake the standing pose into the triangles. The editable root
                // is shared with the collider, placement and undo code.
                for(int i=0;i<vertices.Count;i++)
                {
                    Vector3 p=vertices[i], n=normals[i];
                    vertices[i]=new Vector3(.040f-p.y,p.z+.150f,-p.x);
                    normals[i]=new Vector3(-n.y,n.z,-n.x);
                }
            }

            void ItxBoard()
            {
                ItxBoardSurface();
                ItxComponents();
                ItxMark();
                ItxIo();
                ItxSlots();
                ItxFan();
            }
        }
    }
}
