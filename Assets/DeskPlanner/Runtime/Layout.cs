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
        public float gap;   // Monitor to PC, in cm. Infinite when the PC is on the floor.
        public int mask;    // Bit i is set for every item involved in a conflict.
        public string message;
    }

    [Serializable]
    public class Layout
    {
        public int size = 24, finish = 0;
        public float yaw = 0f;
        public bool pcOnFloor, monitorArm;
        public float ArmZ { get { return Mm(4,1)*.0005f - .03f; } }

        // A missing model or mount in pre-2.3 plans means the original tower.
        // Keep its editable dimensions and the last desktop pose even when
        // temporarily using a fixed-size board behind the display.
        public int pcModel, pcVesa;
        public int pcFace; // Supporting face: bottom, top, left, right, front, back.
        public bool pcOpen;

        // Keep the parameterless constructor compatible with legacy plans.
        // This position leaves room for all six faces on the default desk.
        public static Layout NewPlan()
        {
            var plan = new Layout { pcModel = 2, pcOpen = true };
            plan.items[PC] = new ItemPose(.445f, .12f);
            return plan;
        }
        public string PcName { get { return pcModel == 1 ? "Repka Pi 5" :
            pcModel == 2 ? "Repka 5 Mini-ITX" : "Системный блок"; } }
        public const float MountDepth = .032f;
        public float MountSide { get { return pcVesa == 100 ? .114f : .090f; } }
        public float MountedY { get { return .105f + Mm(Monitor,0)*.00028125f; } }

        // The adapter touches the 36 mm display enclosure. It is offset to
        // the right so that the centre of the screen stays free for the arm.
        // Return a derived pose without mutating the PC's desktop position.
        public ItemPose MountedPose()
        {
            ItemPose screen = items[Monitor];
            double radians = (screen.angle % 360) * (Math.PI / 180);
            double c = Math.Cos(radians), s = Math.Sin(radians);
            const double x = .125, z = .018 + MountDepth*.5;
            return new ItemPose(screen.x + (float)(x*c + z*s),
                                screen.z + (float)(z*c - x*s), screen.angle);
        }

        public bool SetVesa(int mm)
        {
            if (pcModel != 1 || (mm != 0 && mm != 75 && mm != 100)) return false;
            pcVesa = mm;
            return true;
        }

        public bool SetPcModel(int model)
        {
            if (model < 0 || model > 2 || !HasValidData()) return false;
            if (model == pcModel) return true;
            pcModel = model;
            pcVesa = 0;
            pcFace = 0;
            pcOpen = model == 2;
            // Both enclosures can stand on the floor. Keep the chosen pose
            // and report any overlap with the feet after a change of size.
            if (pcOnFloor && model != 1) return true;
            bool fromFloor = pcOnFloor;
            pcOnFloor = false;
            // Keep a valid manual placement, including the rotation on the desk.
            if (fromFloor || (Check(PC).mask & (1 << PC)) != 0)
            {
                bool sideways = Mm(PC,1) > Mm(Desk,1);
                int w = Mm(PC,sideways ? 1 : 0), d = Mm(PC,sideways ? 0 : 1);
                float side = items[PC].x < 0 ? -1f : 1f;
                float x = side*((Mm(Desk,0)-w)*.0005f-.03f);
                float z = model == 2 ? (Mm(Desk,1)-d)*.0005f-.03f : 0;
                items[PC] = new ItemPose(x,z,sideways ? 90 : 0);
                if ((Check(PC).mask & (1 << PC)) != 0)
                {
                    // FreeSpot searches axis-aligned footprints. Width and
                    // depth above are already swapped for a deep tower.
                    items[PC] = FreeSpot(w,d,Mm(PC,2),true);
                    if (sideways) items[PC].angle = 90;
                }
            }
            return true;
        }

        [Serializable]
        public class ExtraItem
        {
            public string name;
            public int width, depth, height;
            public ItemPose pose;
        }

        public const int MaxExtras = 6;
        public ExtraItem[] extras = new ExtraItem[0];
        public int ExtraCount { get { return extras == null ? 0 : extras.Length; } }
        // Zero means "use the original model". JsonUtility returns zero for
        // missing fields in plans created before dimensions were editable.
        public int pcWidthMm, pcDepthMm, pcHeightMm;
        public int keyboardWidthMm, keyboardDepthMm;
        public int mouseWidthMm, mouseDepthMm;
        public int deskWidthMm, deskDepthMm;
        // Metres relative to the tabletop centre. +Z points away from the user.
        // Angles are degrees around Unity's positive Y axis. The table's own yaw
        // rotates the whole layout and therefore never changes local clearances.
        public ItemPose[] items = {
            new ItemPose(0f, .12f),      // monitor
            new ItemPose(.46f, 0f),      // PC
            new ItemPose(-.08f, -.16f),  // keyboard
            new ItemPose(.25f, -.16f)    // mouse
        };

        const int Monitor = 0, PC = 1, Keyboard = 2, Mouse = 3, Desk = 4, FirstExtra = 5;
        const double Epsilon = 1e-6; // Touching is allowed, including float roundoff.
        static readonly string[] Names = { "Монитор", "ПК", "Клавиатура", "Мышь" };
        // Width, depth and height in millimetres. Monitor size is a preset.
        static readonly int[,] Minimum = {
            {550,180,414}, {120,250,250}, {250,100,32}, {45,80,40}, {1000,500,750}, {10,10,10}
        };
        static readonly int[,] Maximum = {
            {730,240,516}, {350,600,600}, {520,240,32}, {100,160,40}, {2000,1000,750}, {2000,1000,1500}
        };
        public static int MinMm(int id, int axis) { return Minimum[Math.Min(id,FirstExtra),axis]; }
        public static int MaxMm(int id, int axis) { return Maximum[Math.Min(id,FirstExtra),axis]; }

        bool IsExtra(int id) { return id >= FirstExtra && id < FirstExtra + ExtraCount; }
        bool IsItem(int id) { return (id >= Monitor && id < Desk) || IsExtra(id); }

        public ItemPose Pose(int id)
        {
            if (id >= Monitor && id < Desk) return items[id];
            return IsExtra(id) ? extras[id-FirstExtra].pose : null;
        }

        public string ExtraName(int id)
        {
            return IsExtra(id) ? extras[id-FirstExtra].name : "";
        }

        static bool ValidName(string name)
        {
            if (string.IsNullOrWhiteSpace(name) || name.Length > 20) return false;
            foreach (char ch in name) if (char.IsControl(ch)) return false;
            return true;
        }

        public bool RenameExtra(int id, string name)
        {
            name = (name ?? "").Trim();
            if (!IsExtra(id) || !ValidName(name)) return false;
            extras[id-FirstExtra].name = name;
            return true;
        }

        public void RemoveExtra(int id)
        {
            if (!IsExtra(id)) return;
            int index = id - FirstExtra;
            Array.Copy(extras,index+1,extras,index,ExtraCount-index-1);
            Array.Resize(ref extras,ExtraCount-1);
        }

        public int AddExtra(string name, int w, int d, int h)
        {
            name = (name ?? "").Trim();
            int count = ExtraCount;
            int id = FirstExtra + count;
            if (count >= MaxExtras || !ValidName(name) || !HasValidData() ||
                !Within(id,0,w) || !Within(id,1,d) || !Within(id,2,h)) return -1;
            if (w > Mm(Desk,0) || d > Mm(Desk,1)) return -1;
            ItemPose p = FreeSpot(w,d,h,false);
            Array.Resize(ref extras,count+1);
            extras[count] = new ExtraItem { name=name, width=w, depth=d, height=h, pose=p };
            return id;
        }

        ItemPose FreeSpot(int w, int d, int h, bool movingPC)
        {
            int freeWidth = Mm(Desk,0)-w, freeDepth = Mm(Desk,1)-d;
            var geometry = new Geometry(this);
            var p = new ItemPose();
            // Sample both limits, including an exact fit on either axis. Prefer
            // a spot away from edges and other objects, then allow contact.
            int nx = (freeWidth+19)/20, nz = (freeDepth+19)/20;
            bool found = false;
            for (int pass = 0; pass <= 1 && !found; pass++)
            for (int row = 0; row <= nz && !found; row++)
            for (int col = 0; col <= nx && !found; col++)
            {
                if (pass == 0 && (col == 0 || col == nx || row == 0 || row == nz)) continue;
                p.x = nx == 0 ? 0 : freeWidth*.001f*((float)col/nx-.5f);
                p.z = nz == 0 ? 0 : freeDepth*.001f*(.5f-(float)row/nz);
                var test = new Box(p,w*.001,d*.001,h*.001);
                found = geometry.Fits(test,pass == 0 ? .01 : 0,movingPC);
            }
            if (!found) p.x = p.z = 0; // keep the new object editable and flag conflicts
            return p;
        }

        static int Value(int mm, int standard) { return mm == 0 ? standard : mm; }

        // Nominal upright dimensions, independent of the supporting face.
        // Opening the removable panel leaves the outer frame unchanged.
        public int CaseMm(int axis)
        {
            if (axis < 0 || axis > 2) throw new ArgumentOutOfRangeException("axis");
            // Pi 5 envelope rounded outwards from the STL (repka-pi.ru/docs/136).
            // Mini-ITX case estimated from the photo at repka-pi.ru/mini_itx.
            if (pcModel == 1) return axis == 0 ? 89 : axis == 1 ? 58 : 21;
            if (pcModel == 2) return axis == 0 ? 80 : axis == 1 ? 310 : 300;
            return axis == 0 ? Value(pcWidthMm,220) : axis == 1 ? Value(pcDepthMm,440) : Value(pcHeightMm,450);
        }

        public int Mm(int id, int axis)
        {
            if (axis < 0 || axis > 2) throw new ArgumentOutOfRangeException("axis");
            switch (id)
            {
                case Monitor:
                    int w = size == 32 ? 730 : size == 27 ? 620 : 550;
                    if (axis == 0) return w;
                    if (axis == 1) return size == 32 ? 240 : size == 27 ? 220 : 180;
                    return 105 + (w * 9 + 8) / 16; // overall height, including the stand
                case PC:
                    if (pcFace == 2 || pcFace == 3) return CaseMm(2-axis);
                    if (pcFace == 4 || pcFace == 5) return CaseMm(axis == 0 ? 0 : 3-axis);
                    return CaseMm(axis);
                case Keyboard:
                    return axis == 0 ? Value(keyboardWidthMm,440) : axis == 1 ? Value(keyboardDepthMm,150) : 32;
                case Mouse:
                    return axis == 0 ? Value(mouseWidthMm,68) : axis == 1 ? Value(mouseDepthMm,115) : 40;
                case Desk:
                    return axis == 0 ? Value(deskWidthMm,1200) : axis == 1 ? Value(deskDepthMm,600) : 750;
                default:
                    if (!IsExtra(id)) throw new ArgumentOutOfRangeException("id");
                    var item = extras[id-FirstExtra];
                    return axis == 0 ? item.width : axis == 1 ? item.depth : item.height;
            }
        }

        static bool Within(int id, int axis, int mm)
        {
            return mm >= MinMm(id,axis) && mm <= MaxMm(id,axis);
        }

        // A valid resize may reveal conflicts. Keep it editable and let Check
        // report them, just as it does when switching monitor presets.
        public bool SetDimensions(int id, int w, int d, int h)
        {
            if (id < PC || (id == PC && pcModel != 0) || (id > Desk && !IsExtra(id))) return false;
            if (h == 0 && id >= Keyboard && id <= Desk) h = Mm(id,2);
            if (!Within(id,0,w) || !Within(id,1,d) || !Within(id,2,h)) return false;
            switch (id)
            {
                case PC: pcWidthMm=w; pcDepthMm=d; pcHeightMm=h; break;
                case Keyboard: keyboardWidthMm=w; keyboardDepthMm=d; break;
                case Mouse: mouseWidthMm=w; mouseDepthMm=d; break;
                case Desk: deskWidthMm=w; deskDepthMm=d; break;
                default:
                    var item = extras[id-FirstExtra];
                    item.width=w; item.depth=d; item.height=h;
                    break;
            }
            return true;
        }

        public Layout Copy()
        {
            Layout copy = (Layout)MemberwiseClone();
            copy.extras = new ExtraItem[ExtraCount];
            for (int i = 0; i < ExtraCount; i++)
            {
                ExtraItem item = extras[i];
                if (item == null) continue;
                ItemPose p = item.pose;
                copy.extras[i] = new ExtraItem {
                    name=item.name, width=item.width, depth=item.depth, height=item.height,
                    pose=p == null ? null : new ItemPose(p.x,p.z,p.angle)
                };
            }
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
            if (ExtraCount > MaxExtras || pcModel < 0 || pcModel > 2 ||
                pcFace < 0 || pcFace > 5 ||
                (pcModel == 1 && (pcOnFloor || pcOpen || pcFace != 0)) ||
                (pcVesa != 0 && (pcModel != 1 || (pcVesa != 75 && pcVesa != 100)))) return false;
            // Validate the stored tower even when the active model hides it.
            if ((pcWidthMm != 0 && !Within(PC,0,pcWidthMm)) ||
                (pcDepthMm != 0 && !Within(PC,1,pcDepthMm)) ||
                (pcHeightMm != 0 && !Within(PC,2,pcHeightMm))) return false;
            for (int id = Monitor; id < FirstExtra + ExtraCount; id++)
            {
                if (id == Desk) continue;
                if (id >= FirstExtra && (extras[id-FirstExtra] == null || !ValidName(ExtraName(id)))) return false;
                ItemPose p = Pose(id);
                if (p == null || !Finite(p.x) || !Finite(p.z) || !Finite(p.angle)) return false;
            }
            for (int id = Keyboard; id < FirstExtra + ExtraCount; id++)
                for (int axis = 0; axis < 3; axis++)
                    if (!Within(id,axis,Mm(id,axis))) return false;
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

            public Box(double centreX, double width, double depth, double bottom, double top, double centreZ = 0)
            {
                x = centreX; z = centreZ; c = 1; s = 0;
                w = width * .5; d = depth * .5;
                this.bottom = bottom; this.top = top;
            }

            public double Margin(double halfWidth, double halfDepth)
            {
                double dx = halfWidth - Math.Abs(x) - w * Math.Abs(c) - d * Math.Abs(s);
                double dz = halfDepth - Math.Abs(z) - w * Math.Abs(s) - d * Math.Abs(c);
                return Math.Min(dx, dz);
            }
        }

        // For two disjoint rectangles a closest point is always a corner of
        // at least one of them. Project each corner onto the other footprint.
        static double CornerDistanceSquared(Box a, Box b)
        {
            double best = double.PositiveInfinity;
            for (int i = -1; i <= 1; i += 2)
            for (int j = -1; j <= 1; j += 2)
            {
                double dx = a.x - b.x + i*a.w*a.c + j*a.d*a.s;
                double dz = a.z - b.z - i*a.w*a.s + j*a.d*a.c;
                double x = Math.Max(0, Math.Abs(dx*b.c - dz*b.s) - b.w);
                double z = Math.Max(0, Math.Abs(dx*b.s + dz*b.c) - b.d);
                best = Math.Min(best, x*x + z*z);
            }
            return best;
        }

        // SAT gives signed penetration and detects contact. For separated
        // bodies the distance readout also accounts for diagonal gaps.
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
            double gap = Math.Max(Math.Max(ax, az), Math.Max(bx, bz));
            if (gap <= Epsilon) return gap;
            if (s < 1e-12 || c < 1e-12)
            {
                if (ax <= 0 || az <= 0) return gap;
                return Math.Sqrt(ax*ax + az*az);
            }
            return Math.Sqrt(Math.Min(CornerDistanceSquared(a,b), CornerDistanceSquared(b,a)));
        }

        static float Centimetres(double metres)
        {
            if (double.IsPositiveInfinity(metres)) return float.PositiveInfinity;
            if (Math.Abs(metres) <= Epsilon) return 0f;
            return (float)Math.Min(float.MaxValue, Math.Round(metres * 100, 4));
        }

        static string LengthText(float cm)
        {
            if (cm > 0 && cm < .05f) return "менее 0,1 см";
            return cm.ToString("0.#", CultureInfo.InvariantCulture).Replace('.', ',') + " см";
        }

        // Collision checks and measurements share exactly the same geometry.
        // All coordinates are in metres in the tabletop frame.
        struct Geometry
        {
            readonly Box monitorBase, column, panel, beam, computer, keyboard, mouse, zone;
            readonly Box[] extra;
            readonly double halfWidth, halfDepth;
            readonly bool onFloor, arm, mounted;

            static Box Equipment(Layout l, int id, double y = 0)
            {
                return new Box(l.Pose(id), l.Mm(id,0)*.001, l.Mm(id,1)*.001, l.Mm(id,2)*.001, y);
            }

            public Geometry(Layout l)
            {
                halfWidth = l.Mm(Desk,0)*.0005;
                halfDepth = l.Mm(Desk,1)*.0005;
                onFloor = l.pcOnFloor;
                mounted = l.pcVesa != 0;
                ItemPose screen = l.items[Monitor];
                double width = l.Mm(Monitor,0)*.001;
                arm = l.monitorArm;
                if (arm)
                {
                    // The clamp and arm stay parallel to desk axes. Only the
                    // screen swivels. The horizontal beam runs to its centre.
                    double z = l.ArmZ, y = .105 + width*.28125;
                    monitorBase = new Box(screen.x,.08,.06,0,.02,z);
                    column = new Box(screen.x,.04,.04,.02,y+.02,z);
                    beam = new Box(screen.x,.04,Math.Abs(z-screen.z),y-.02,y+.02,(z+screen.z)*.5);
                }
                else
                {
                    monitorBase = new Box(screen, .24, l.Mm(Monitor,1)*.001, .018);
                    column = new Box(screen, .04, .04, .087, .018);
                    beam = default(Box);
                }
                panel = new Box(screen, width, .036, width * .5625, .105);
                computer = mounted
                    ? new Box(l.MountedPose(), l.MountSide, MountDepth, l.MountSide, l.MountedY - l.MountSide*.5)
                    : Equipment(l, PC, onFloor ? -.75 : 0);
                keyboard = Equipment(l, Keyboard);
                mouse = Equipment(l, Mouse);
                zone = new Box(l.items[Mouse], .20, .20, .04, parallelToDesk: true);
                extra = l.ExtraCount == 0 ? null : new Box[l.ExtraCount];
                for (int i = 0; i < l.ExtraCount; i++) extra[i] = Equipment(l,FirstExtra+i);
            }

            Box Support(int id)
            {
                switch (id)
                {
                    case Monitor: return monitorBase;
                    case PC: return computer;
                    case Keyboard: return keyboard;
                    case Mouse: return mouse;
                    default: return extra[id-FirstExtra];
                }
            }

            public double Edge(int id, out bool travel)
            {
                travel = false;
                if (id == PC && (onFloor || mounted)) return double.PositiveInfinity;
                if (id == Monitor && arm)
                {
                    // The clamp always meets the back edge. Measure usable
                    // travel before a side edge, the front or a reach limit.
                    double reach = monitorBase.z - panel.z;
                    double margin = Math.Min(halfWidth-Math.Abs(panel.x)-.04,halfDepth-Math.Abs(panel.z));
                    return Math.Min(margin,Math.Min(reach-.06,.60-reach));
                }
                double gap = Support(id).Margin(halfWidth, halfDepth);
                if (id != Mouse) return gap;
                double free = zone.Margin(halfWidth, halfDepth);
                travel = free < gap;
                return Math.Min(gap, free);
            }

            double ToBox(int i, Box b)
            {
                double gap = Separation(Support(i), b);
                if (i == Monitor)
                {
                    gap = Math.Min(gap, Math.Min(Separation(column,b), Separation(panel,b)));
                    if (arm) gap = Math.Min(gap, Separation(beam,b));
                }
                return gap;
            }

            public bool Fits(Box candidate, double padding, bool movingPC)
            {
                double limit = padding - Epsilon;
                if (ToBox(Monitor,candidate) < limit || (!movingPC && Separation(computer,candidate) < limit) ||
                    Separation(keyboard,candidate) < limit || Separation(mouse,candidate) < limit ||
                    Separation(zone,candidate) < limit) return false;
                if (extra != null)
                    foreach (Box b in extra) if (Separation(b,candidate) < limit) return false;
                return true;
            }

            public double Pair(int i, int j, out bool travel)
            {
                if (i > j) { int tmp = i; i = j; j = tmp; }
                travel = false;
                double gap = ToBox(i, Support(j));
                if (i != Mouse && j != Mouse) return gap;
                double free = ToBox(i == Mouse ? j : i, zone);
                travel = free < gap;
                return Math.Min(gap, free);
            }

            public double LegGap(int side)
            {
                // Furniture.Desk: post centres at ±503 mm. The 86 mm feet
                // cover the posts. Include the two end caps out to ±281 mm.
                // The lowest crossbar is 632.5 mm above the floor, higher
                // than the tallest case allowed by SetDimensions (600 mm).
                double sx = halfWidth/.60, sz = halfDepth/.30;
                var leg = new Box(side*.503*sx, .086*sx, .562*sz, -.75, -.15);
                return Separation(computer,leg);
            }
        }

        public float ClearanceCm(int id1, int id2)
        {
            if (!HasValidData() || !IsItem(id1) || !IsItem(id2))
                return float.NaN;
            if (id1 == id2) return 0;
            bool travel;
            return Centimetres(new Geometry(this).Pair(id1,id2,out travel));
        }

        public float EdgeCm(int id)
        {
            if (!HasValidData() || !IsItem(id)) return float.NaN;
            bool travel;
            return Centimetres(new Geometry(this).Edge(id,out travel));
        }

        public float LegCm(int side)
        {
            if (!HasValidData() || (side != -1 && side != 1)) return float.NaN;
            if (!pcOnFloor) return float.PositiveInfinity;
            return Centimetres(new Geometry(this).LegGap(side));
        }

        // Collect the full mask even when several errors compete for the
        // status line. The selected item wins, then its edge violations.
        struct Issues
        {
            public Result result;
            int priority, first, second;
            double overlap;
            bool zone;

            public void Add(int focus, int i, int j, double gap, bool travel)
            {
                if (gap >= -Epsilon) return;
                result.mask |= 1 << i;
                if (j < 0) result.outside = true;
                else result.mask |= 1 << j;
                int rank = j < 0 ? 2 : 1;
                if (focus >= 0 && (i == focus || j == focus)) rank += 2;
                if (rank <= priority) return;
                priority = rank; first = i; second = j; zone = travel; overlap = -gap;
            }

            static string Name(Layout l, int id)
            {
                if (id == PC && l.pcModel != 0) return l.PcName;
                return id < Desk ? Names[id] : "«" + l.ExtraName(id) + "»";
            }

            public string Describe(Layout l)
            {
                if (result.mask == 0) return "Предметы размещены без пересечений";
                string amount = LengthText(Centimetres(overlap));
                if (second < 0)
                {
                    if (first == Monitor && l.monitorArm)
                    {
                        ItemPose screen = l.items[Monitor];
                        if (Math.Abs(screen.x)+.04 > l.Mm(Desk,0)*.0005 + Epsilon)
                            return "Зажим монитора выходит за боковой край стола";
                        if (Math.Abs(screen.z) > l.Mm(Desk,1)*.0005 + Epsilon)
                            return "Центр монитора должен оставаться над столом";
                        return l.ArmZ-screen.z < .06 ? "Оставьте 6 см между монитором и стойкой" :
                            "Монитор дальше 60 см от стойки кронштейна";
                    }
                    string name = zone ? "Зона мыши" : first == Monitor ? "Опора монитора" : Name(l,first);
                    return name + " за краем стола на " + amount;
                }
                if (second == Desk) return Name(l,PC) + " и ножка стола пересекаются на " + amount;
                if (first == Monitor && second == PC && l.pcVesa != 0)
                    return "Крепление VESA задевает кронштейн на " + amount;
                string a = zone ? "Зона мыши" : Name(l,first);
                int other = zone && second == Mouse ? first : second;
                string b = other == PC || other >= FirstExtra ? Name(l,other) : Names[other].ToLowerInvariant();
                return a + " и " + b + " пересекаются на " + amount;
            }
        }

        public Result Check(int focus = -1)
        {
            if (!HasValidData())
                return new Result { mask = 15, message = "Некорректные данные расстановки" };

            var geometry = new Geometry(this);
            var issues = new Issues();
            bool travel;
            for (int i = Monitor; i < FirstExtra + ExtraCount; i++)
            {
                if (i == Desk) continue;
                double margin = geometry.Edge(i, out travel);
                issues.Add(focus, i, -1, margin, travel);
                for (int j = i + 1; j < FirstExtra + ExtraCount; j++)
                {
                    if (j == Desk) continue;
                    double gap = geometry.Pair(i,j,out travel);
                    if (i == Monitor && j == PC) issues.result.gap = Centimetres(gap);
                    issues.Add(focus, i, j, gap, travel);
                }
            }
            if (pcOnFloor)
                issues.Add(focus, PC, Desk, Math.Min(geometry.LegGap(-1),geometry.LegGap(1)), false);
            issues.result.ok = issues.result.mask == 0;
            issues.result.message = issues.Describe(this);
            return issues.result;
        }
    }
}
