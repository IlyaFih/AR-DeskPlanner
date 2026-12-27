using System;
using System.Diagnostics;
using System.Globalization;
using DeskPlanner;
public class Profile {
    static Layout[] inputs={new Layout(),new Layout(),new Layout(),new Layout()};
    public static double Bench(int count) {
        int conflicts=0;
        double sum=0;
        var watch=Stopwatch.StartNew();
        for(int i=0;i<count;i++) {
            Result r=inputs[i%4].Check();
            if(!r.ok)conflicts++;
            sum+=r.gap;
        }
        watch.Stop();
        if(conflicts!=count/4 || Math.Abs(sum-(double)count/4*12.5)>0.001) throw new Exception("Invalid series");
        return watch.Elapsed.TotalMilliseconds;
    }
    public static void Main(){
        CultureInfo.CurrentCulture=CultureInfo.InvariantCulture;
        inputs[1].size=27; inputs[2].size=32; inputs[3].size=32;inputs[3].items[0].x=-0.04f;
        Bench(10000);
        double[] dt=new double[11];
        for(int i=0;i<dt.Length;i++){dt[i]=Bench(100000);Console.WriteLine(dt[i]);}
        Array.Sort(dt);
        Console.WriteLine("min={0}, med={1}, max={2}, usec={3}",dt[0],dt[5],dt[10],dt[5]/100.0);
    }
}
