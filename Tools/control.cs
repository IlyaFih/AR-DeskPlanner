using System;
using DeskPlanner;
public class Control
{
    static int checks=0;
    static void Expect(string name, bool pass)
    {
        if(!pass)throw new Exception(name);
        Console.WriteLine("OK "+name);checks++;
    }
    public static void Main(){
        Layout l=new Layout();
        int[] sizes={24,27,32}; int[] halfWidths={275,310,365};
        int count=0,totalValid=0,totalInvalid=0;
        for(int i=0;i<3;i++){
            int valid=0,invalid=0;
            l.size=sizes[i];
            for(int x=-100;x<=100;x++){
                int gap=350-x-halfWidths[i];
                l.items[0].x=x/1000f;
                for(int a=0;a<360;a+=45){
                    l.yaw=a;
                    Result r=l.Check();
                    if(r.ok!=(gap>=0)||Math.Abs(r.gap*10-gap)>.001||r.outside||r.mask!=(gap<0?3:0))
                        throw new Exception(string.Format("Invalid case {0}, x {1}, angle {2}, gap {3} mm, result {4} cm",sizes[i],x,a,gap,r.gap));
                    if(r.ok)valid++;else invalid++;
                    count++;
                }
            }
            Console.WriteLine("Size {0} Valid {1} Invalid {2}",l.size,valid,invalid);
            totalValid+=valid;totalInvalid+=invalid;
        }
        Console.WriteLine("Grid: {0} Valid {1} Invalid {2}",count,totalValid,totalInvalid);
        Layout p=new Layout();
        p.items[2].angle=90;
        Expect("keyboard rotated past front",p.Check().outside && p.Check().mask==5);
        p=new Layout();
        p.items[3].x=.26f;
        Expect("mouse zone vs pc",!p.Check().ok&&p.Check().mask==10&&!p.Check().outside);
        p=new Layout();
        p.items[0].x=-.49f;
        Expect("base overhang",p.Check().outside&&p.Check().mask==1);
        p=new Layout();
        p.items[0].x=-.48f;
        Expect("base touch edge accepted",p.Check().ok);
        p=new Layout();
        p.size=32;p.items[0].x=-.0149f;
        Expect("0.1 mm rejected",!p.Check().ok&&Math.Abs(p.Check().gap+.01f)<1e-4);
        p=new Layout();
        p.items[0]=new ItemPose(-.18f,.09f,-45f);
        float offset=.155f/(float)Math.Sqrt(2);
        p.items[2]=new ItemPose(-.18f+offset,.09f-offset,-45f);
        Expect("diagonal overlap",p.Check().mask==5);
        offset=.175f/(float)Math.Sqrt(2);
        p.items[2]=new ItemPose(-.18f+offset,.09f-offset,-45f);
        Expect("diagonal separated",p.Check().ok);
        Console.WriteLine("Additional cases: {0}",checks);
    }
}
