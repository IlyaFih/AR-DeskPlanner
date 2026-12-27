using System;
using System.Globalization;

namespace DeskPlanner
{
    [Serializable]
    public class ItemPose
    {
        public float x, z, angle;

        public ItemPose() { }
        public ItemPose(float x, float z, float angle = 0f)
        {
            this.x = x;
            this.z = z;
            this.angle = angle;
        }
    }

    [Serializable]
    public struct Result
    {
        public bool ok, outside;
        public float gap;   // Signed horizontal clearance in centimetres.
        public int mask;    // Bit i is set for every item involved in a conflict.
        public string message;
    }

    [Serializable]
    public class Layout
    {
        public int size = 24, finish = 0;
        public float yaw = 0f;
        // Metres relative to the tabletop centre. +Z points away from the user.
        // Angles are degrees around Unity's positive Y axis. The table's own yaw
        // rotates the whole layout and therefore never changes local clearances.
        public ItemPose[] items = {
            new ItemPose(0f, .12f),      // monitor
            new ItemPose(.46f, 0f),      // PC
            new ItemPose(-.08f, -.16f),  // keyboard
            new ItemPose(.25f, -.16f)    // mouse
        };

        const int Monitor = 0, PC = 1, Keyboard = 2, Mouse = 3;
        const double Epsilon = 1e-6; // Touching is allowed, including float roundoff.
        static readonly string[] Names = { "Монитор", "ПК", "Клавиатура", "Мышь" };

        public Layout Copy()
        {
            Layout copy = (Layout)MemberwiseClone();
            if (items == null) return copy;
            copy.items = new ItemPose[items.Length];
            for (int i = 0; i < items.Length; i++)
            {
                ItemPose p = items[i];
                if (p != null) copy.items[i] = new ItemPose(p.x, p.z, p.angle);
            }
            return copy;
        }

        static bool Finite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        bool HasValidData()
        {
            if ((size != 24 && size != 27 && size != 32) || finish < 0 || finish > 2 ||
                !Finite(yaw) || items == null || items.Length != 4) return false;
            foreach (ItemPose p in items)
                if (p == null || !Finite(p.x) || !Finite(p.z) || !Finite(p.angle)) return false;
            return true;
        }

        public bool IsValid() { return Check().ok; }

        // Upright box with horizontal half-extents w,d. Local X and Z axes are
        // (c,-s) and (s,c), matching Quaternion.Euler(0, angle, 0) in Unity.
        struct Box
        {
            public readonly double x, z, c, s, w, d, bottom, top;
            public Box(ItemPose pose, double width, double depth, double height,
                       double bottom = 0, bool parallelToDesk = false)
            {
                x = pose.x;
                z = pose.z;
                double radians = parallelToDesk ? 0 : (pose.angle % 360) * (Math.PI / 180);
                c = Math.Cos(radians);
                s = Math.Sin(radians);
                w = width * .5;
                d = depth * .5;
                this.bottom = bottom;
                top = bottom + height;
            }

            public double Overhang()
            {
                double dx = Math.Abs(x) + w * Math.Abs(c) + d * Math.Abs(s) - .60;
                double dz = Math.Abs(z) + w * Math.Abs(s) + d * Math.Abs(c) - .30;
                return Math.Max(dx, dz);
            }
        }

        // SAT on the four horizontal axes, after comparing the height intervals.
        // For diagonal separations the positive projection is a lower bound on
        // the Euclidean clearance. Negative values give horizontal penetration.
        static double Separation(Box a, Box b)
        {
            if (a.bottom >= b.top - Epsilon || b.bottom >= a.top - Epsilon)
                return double.PositiveInfinity;
            double dx = b.x - a.x, dz = b.z - a.z;
            double c = Math.Abs(a.c * b.c + a.s * b.s);
            double s = Math.Abs(a.c * b.s - a.s * b.c);
            double ax = Math.Abs(dx * a.c - dz * a.s) - a.w - b.w * c - b.d * s;
            double az = Math.Abs(dx * a.s + dz * a.c) - a.d - b.w * s - b.d * c;
            double bx = Math.Abs(dx * b.c - dz * b.s) - b.w - a.w * c - a.d * s;
            double bz = Math.Abs(dx * b.s + dz * b.c) - b.d - a.w * s - a.d * c;
            return Math.Max(Math.Max(ax, az), Math.Max(bx, bz));
        }

        static float Centimetres(double metres)
        {
            if (Math.Abs(metres) <= Epsilon) return 0f;
            return (float)Math.Min(float.MaxValue, Math.Round(metres * 100, 4));
        }

        static string LengthText(float cm)
        {
            if (cm > 0 && cm < .05f) return "менее 0,1 см";
            return cm.ToString("0.#", CultureInfo.InvariantCulture).Replace('.', ',') + " см";
        }

        static void Outside(ref Result r, int id, double excess, string name)
        {
            if (excess <= Epsilon) return;
            if (!r.outside) r.message = name + " за краем стола на " + LengthText(Centimetres(excess));
            r.outside = true;
            r.mask |= 1 << id;
        }

        static void Conflict(ref Result r, int i, int j, double separation, bool zone)
        {
            if (separation >= -Epsilon) return;
            if (r.mask == 0)
            {
                string other = j == PC ? "ПК" : Names[j].ToLowerInvariant();
                string reason = zone ? "Зона мыши и " : Names[i] + " и ";
                r.message = reason + other + " пересекаются на " + LengthText(Centimetres(-separation));
            }
            r.mask |= (1 << i) | (1 << j);
        }

        public Result Check()
        {
            if (!HasValidData())
                return new Result { mask = 15, message = "Некорректные данные расстановки" };

            double width = size == 24 ? .55 : size == 27 ? .62 : .73;
            double depth = size == 24 ? .18 : size == 27 ? .22 : .24;
            Box[] supports = {
                new Box(items[Monitor], .24, depth, .018),
                new Box(items[PC], .22, .44, .45),
                new Box(items[Keyboard], .44, .15, .032),
                new Box(items[Mouse], .068, .115, .04)
            };
            Box column = new Box(items[Monitor], .04, .04, .087, .018);
            Box panel = new Box(items[Monitor], width, .036, width * .5625, .105);
            Box zone = new Box(items[Mouse], .20, .20, .04, parallelToDesk: true);

            Result result = new Result();
            // Only the feet need to rest on the tabletop. The panel may overhang.
            for (int i = 0; i < supports.Length; i++)
                Outside(ref result, i, supports[i].Overhang(), Names[i]);
            Outside(ref result, Mouse, zone.Overhang(), "Зона мыши");

            for (int i = 0; i < supports.Length; i++)
            {
                for (int j = i + 1; j < supports.Length; j++)
                {
                    double gap = Separation(supports[i], supports[j]);
                    if (i == Monitor)
                    {
                        gap = Math.Min(gap, Separation(column, supports[j]));
                        gap = Math.Min(gap, Separation(panel, supports[j]));
                        if (j == PC) result.gap = Centimetres(gap);
                    }
                    Conflict(ref result, i, j, gap, false);
                }
            }
            // The mouse's travel area is fixed to the desk, independent of how
            // the mouse turns. The panel is above it, the column within the base.
            for (int i = 0; i < Mouse; i++)
                Conflict(ref result, Mouse, i, Separation(zone, supports[i]), true);
            result.ok = result.mask == 0;
            if (result.ok) result.message = "До корпуса ПК " + LengthText(result.gap);
            return result;
        }
    }
}
