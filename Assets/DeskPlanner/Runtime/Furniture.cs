using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeskPlanner
{
    /// <summary>
    /// Furniture and preview studio built entirely from local, indexed geometry.
    /// Each named assembly is editable in the hierarchy and takes one draw call.
    /// All dimensions are metres. The caller owns parent poses and hit testing.
    /// </summary>
    public static partial class Furniture
    {
        const string Prefix = "DeskPlanner / ";
        const int Black = 0x131C23, Graphite = 0x27343D, Steel = 0x42505B;
        const int Silver = 0x96A6AB, Ice = 0xEFF1ED, Mint = 0x85E5C8, Teal = 0x168B83;
        // Negative swatches select procedural surfaces in Surface.shader.
        const int Wood = -1, Grain = -2, Edge = -3, Glow = -4, Screen = -5, Shade = -6;
        static readonly int[] Sides = { -1, 1 };
        static readonly int[] Finishes = { 0xDEAC76, 0x825540, 0xD1DAD9 };
        static readonly int[] Samples = { 0x58A99C, 0xCD876B, 0x739CBF, 0xD2AD62, 0x9E8EBB, 0x93AE74 };

        public static void Build(Transform desk, Transform[] items, Transform room, int size, int finish)
        {
            if (items == null || items.Length != 4)
                throw new ArgumentException("Expected monitor, computer, keyboard and mouse.", nameof(items));

            Desk(desk);
            Finish(desk, finish);
            Monitor(items[0], size);
            Computer(items[1]);
            Keyboard(items[2]);
            Mouse(items[3]);
            if (room != null) Studio(room);
        }

        public static void Finish(Transform desk, int finish)
        {
            int rgb = Finishes[Mathf.Clamp(finish, 0, Finishes.Length - 1)];
            Vector4 wood = new Vector4((rgb >> 16) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, 1);
            foreach (Transform part in desk)
            {
                if (part.CompareTag("EditorOnly")) continue;
                if (part.TryGetComponent(out MeshRenderer renderer) && renderer.sharedMaterial != null &&
                    renderer.sharedMaterial.name == Prefix + "Tabletop")
                    renderer.sharedMaterial.SetVector("_Wood", wood);
            }
        }

        // Mesh and material ownership is per assembly. Do not remove unrelated children,
        // external assets, or anything on the supplied parent.
        public static void Clear(Transform root)
        {
            if (root == null) return;
            for (int i = root.childCount - 1; i >= 0; --i)
            {
                Transform part = root.GetChild(i);
                if (part.CompareTag("EditorOnly")) continue;
                if (!part.TryGetComponent(out MeshFilter filter)) continue;
                Mesh mesh = filter.sharedMesh;
                if (mesh == null || !mesh.name.StartsWith(Prefix, StringComparison.Ordinal)) continue;
                part.gameObject.SetActive(false);
                if (part.TryGetComponent(out MeshRenderer renderer))
                {
                    Material material = renderer.sharedMaterial;
                    renderer.sharedMaterial = null;
                    if (material != null && material.name.StartsWith(Prefix, StringComparison.Ordinal))
                        Release(material);
                }
                filter.sharedMesh = null;
                Release(mesh);
                if (Application.isPlaying) part.SetParent(null, false);
                Release(part.gameObject);
            }
        }

        static void Release(UnityEngine.Object target)
        {
#if UNITY_EDITOR
            if (UnityEditor.EditorUtility.IsPersistent(target)) return;
#endif
            if (Application.isPlaying) UnityEngine.Object.Destroy(target);
            else UnityEngine.Object.DestroyImmediate(target);
        }

        sealed partial class Part
        {
            readonly List<Vector3> vertices = new List<Vector3>();
            readonly List<Vector3> normals = new List<Vector3>();
            readonly List<Color32> colors = new List<Color32>();
            readonly List<Vector3> uv = new List<Vector3>();
            readonly List<int> indices = new List<int>();
            Vector3 center;
            Quaternion rotation;
            Color32 color;
            int kind;

            // Dimension tables use positive offsets toward the front of each product.
            // Reflect the depth and the two rotation axes once on entry to Unity space.
            void Begin(double x, double y, double z, int swatch, double ry = 0, double rx = 0, double rz = 0)
            {
                center = new Vector3((float)x, (float)y, (float)-z);
                rotation = Quaternion.Euler((float)-rx * Mathf.Rad2Deg, (float)-ry * Mathf.Rad2Deg, (float)rz * Mathf.Rad2Deg);
                kind = Math.Max(0, -swatch);
                color = kind != 0 ? new Color32(255,255,255,255) :
                    new Color32((byte)(swatch >> 16), (byte)(swatch >> 8), (byte)swatch, 255);
            }

            int Vertex(Vector3 v, Vector3 n, float u = 0, float t = 0)
            {
                int i = vertices.Count;
                vertices.Add(center + rotation * v);
                normals.Add(rotation * n);
                colors.Add(color);
                uv.Add(new Vector3(u, t, kind));
                return i;
            }

            void Triangle(int a, int b, int c)
            {
                indices.Add(a);
                indices.Add(b);
                indices.Add(c);
            }

            // u points right along the face and v points up, as seen from outside.
            void Face(Vector3 origin, Vector3 u, Vector3 v, Vector3 normal)
            {
                int i = Vertex(origin - u - v, normal);
                Vertex(origin + u - v, normal, 1);
                Vertex(origin + u + v, normal, 1, 1);
                Vertex(origin - u + v, normal, 0, 1);
                Triangle(i, i + 2, i + 1);
                Triangle(i, i + 3, i + 2);
            }

            public void Box(double x, double y, double z, double w, double h, double d,
                            int swatch, double ry = 0, double rx = 0, double rz = 0)
            {
                Begin(x, y, z, swatch, ry, rx, rz);
                Vector3 a = Vector3.right * (float)(w * .5);
                Vector3 b = Vector3.up * (float)(h * .5);
                Vector3 c = Vector3.forward * (float)(d * .5);
                Face(-c, a, b, Vector3.back);
                Face(c, -a, b, Vector3.forward);
                Face(a, c, b, Vector3.right);
                Face(-a, -c, b, Vector3.left);
                Face(b, a, c, Vector3.up);
                Face(-b, -a, c, Vector3.down);
            }

            public void Cylinder(double x, double y, double z, double radius, double height,
                                 int swatch, int count = 32, double rx = 0, double rz = 0)
            {
                Begin(x, y, z, swatch, 0, rx, rz);
                Vector3 top = Vector3.up * (float)(height * .5);
                int up = Vertex(top, Vector3.up);
                int down = Vertex(-top, Vector3.down);
                int first = vertices.Count;
                for (int i = 0; i < count; ++i)
                {
                    float angle = 2 * Mathf.PI * i / count;
                    Vector3 n = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
                    Vector3 r = n * (float)radius;
                    int a = Vertex(r + top, n);
                    Vertex(r - top, n);
                    Vertex(r + top, Vector3.up);
                    Vertex(r - top, Vector3.down);
                    int b = i + 1 == count ? first : a + 4;
                    Triangle(up, b + 2, a + 2);
                    Triangle(down, a + 3, b + 3);
                    Triangle(a, b, a + 1);
                    Triangle(a + 1, b, b + 1);
                }
            }

            public void FrontDisk(double x, double y, double z, double r, double h, int color, int sides = 32)
                => Cylinder(x,y,z,r,h,color,sides,Math.PI / 2);
            public void SideDisk(double x, double y, double z, double r, double h, int color, int sides = 24)
                => Cylinder(x,y,z,r,h,color,sides,0,Math.PI / 2);

            public void Ball(double x, double y, double z, double w, double h, double d, int swatch)
            {
                Begin(x, y, z, swatch);
                const int cols = 16, rows = 10;
                Vector3 radius = new Vector3((float)w, (float)h, (float)d) * .5f;
                int first = vertices.Count;
                for (int j = 0; j <= rows; ++j)
                {
                    float angle = (j / (float)rows - .5f) * Mathf.PI;
                    float r = Mathf.Cos(angle);
                    for (int i = 0; i < cols; ++i)
                    {
                        float a = i * 2 * Mathf.PI / cols;
                        Vector3 p = new Vector3(Mathf.Cos(a)*r, Mathf.Sin(angle), Mathf.Sin(a)*r);
                        Vector3 normal = new Vector3(p.x/radius.x, p.y/radius.y, p.z/radius.z).normalized;
                        int k = Vertex(Vector3.Scale(p, radius), normal);
                        if (j == 0) continue;
                        int next = first + j * cols + (i + 1) % cols;
                        if (j > 1) Triangle(k - cols, k, next - cols);
                        if (j < rows) Triangle(next - cols, k, next);
                    }
                }
            }

            // Rounded rectangular rings give a continuous edge normal, even on a
            // non-uniformly scaled model. Keep the opaque mesh in the unit bounds.
            public void Sample(int swatch)
            {
                Begin(0,0,0,swatch);
                var paint = color;
                const int steps = 5, count = 4*(steps+1);
                const float corner = .095f, bevel = .05f, offset = .5f-corner;
                int first = vertices.Count;
                void Ring(float height, float latitude, float tint)
                {
                    float c = Mathf.Cos(latitude*Mathf.Deg2Rad), s = Mathf.Sin(latitude*Mathf.Deg2Rad);
                    float radius = corner-bevel*(1-c);
                    color = new Color32((byte)(paint.r*tint), (byte)(paint.g*tint), (byte)(paint.b*tint), 255);
                    int row = vertices.Count;
                    for (int q = 0; q < 4; q++)
                    {
                        float x = q == 0 || q == 3 ? offset : -offset;
                        float z = q < 2 ? offset : -offset;
                        for (int k = 0; k <= steps; k++)
                        {
                            float a = (q + (float)k/steps)*Mathf.PI*.5f;
                            float u = Mathf.Cos(a), v = Mathf.Sin(a);
                            Vertex(new Vector3(x+u*radius,height+bevel*s,z+v*radius),new Vector3(u*c,s,v*c));
                        }
                    }
                    if (row == first) return;
                    for (int i = 0; i < count; i++)
                    {
                        int a = row+i, b = row+(i+1)%count;
                        Triangle(a-count,a,b-count);
                        Triangle(b-count,a,b);
                    }
                }

                // Dark foot and a narrow seam, then a soft highlight on the lid.
                Ring(bevel,-90,.70f); Ring(bevel,-60,.74f); Ring(bevel,-30,.80f);
                Ring(bevel,0,.84f); Ring(.087f,0,.84f); Ring(.10f,0,.97f);
                Ring(1-bevel,0,1); Ring(1-bevel,30,1.02f); Ring(1-bevel,60,1.05f);
                Ring(1-bevel,90,1.06f);
                int last = vertices.Count-count;
                int top = Vertex(Vector3.up,Vector3.up);
                color = colors[first];
                int bottom = Vertex(Vector3.zero,Vector3.down);
                for (int i = 0; i < count; i++)
                {
                    int next = (i+1)%count;
                    Triangle(bottom,first+i,first+next);
                    Triangle(top,last+next,last+i);
                }
            }

            public Transform Save(Transform root, string name, bool studio = false, bool shadow = false)
            {
                Shader surface = Resources.Load<Shader>("Surface");
                if (!surface) throw new InvalidOperationException("Missing Resources/Surface.shader");
                var mesh = new Mesh { name = Prefix + name };
                if (vertices.Count > 65535) mesh.indexFormat = IndexFormat.UInt32;
                mesh.SetVertices(vertices);
                mesh.SetNormals(normals);
                mesh.SetColors(colors);
                mesh.SetUVs(0, uv);
                mesh.SetTriangles(indices, 0, true);
                var mat = new Material(surface) { name = mesh.name };
                if (studio) mat.SetFloat("_Room", 1f);
                if (shadow)
                {
                    mat.SetInt("_Src", (int)BlendMode.SrcAlpha);
                    mat.SetInt("_Dst", (int)BlendMode.OneMinusSrcAlpha);
                    mat.SetInt("_Depth", 0);
                    mat.renderQueue = (int)RenderQueue.Transparent - 10;
                }
                var part = new GameObject(name) { layer = root.gameObject.layer };
                part.transform.SetParent(root, false);
                part.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = part.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = mat;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.lightProbeUsage = LightProbeUsage.Off;
                renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                vertices.Clear();
                normals.Clear();
                colors.Clear();
                uv.Clear();
                indices.Clear();
                return part.transform;
            }

            public static void Shadow(Transform root, double w, double d)
            {
                var plane = new Part();
                plane.Begin(.008, .00035, .005, Shade);
                plane.Face(Vector3.zero, Vector3.right * (float)(.65*w), Vector3.forward * (float)(.65*d), Vector3.up);
                plane.Save(root, "Contact shadow", shadow: true);
            }
        }

        static void Desk(Transform root)
        {
            var part = new Part();
            // Solid top, narrow lipping and interrupted lines of grain.
            part.Box(0, -.018125, -.00075, 1.20, .03275, .5985, Edge);
            part.Box(0, -.001, 0, 1.20, .0015, .60, Wood);
            part.Box(0, -.015, .299, 1.196, .024, .002, Wood);
            for (int k = 0; k<23; k++) {
                double w = .08+((k*137)%429)/1000.0;
                double x = (.59-w/2)*Math.Sin(7.7*k);
                part.Box(x, -.00015, -.28+k*.0254, w, .00030, .00065+(k%4)*.00026, Grain);
            }
            part.Save(root, "Tabletop");

            part.Box(0, -.063, -.075, 1.022, .052, .082, Graphite);
            part.Box(0, -.095, -.205, .87, .045, .089, Steel);
            part.Box(0, -.095, -.158, .862, .036, .006, Graphite);
            foreach (int sign in Sides) {
                double x = .503*sign;
                part.Box(x, -.051, 0, .094, .033, .488, Graphite);
                part.Box(x, -.249, 0, .074, .37, .075, Graphite);
                part.Box(x, -.428, 0, .078, .018, .079, Black);
                part.Box(x, -.573, 0, .064, .272, .063, Steel);
                part.Box(x, -.698, 0, .078, .04, .078, Black);
                part.Box(x, -.715, 0, .086, .036, .538, Graphite);
                foreach (int a in Sides) {
                    part.Box(x, -.716, a*.269, .082, .031, .024, Black);
                    part.Cylinder(x, -.7415, a*.221, .027, .017, Black, 16);
                    part.FrontDisk(x+a*.022, -.079, .039, .004, .004, Silver, 10);
                }
                part.Box(x, -.124, .038, .036, .004, .002, Glow);
            }
            part.Box(.36, -.05, .247, .116, .031, .071, Black);
            part.Box(.36, -.049, .284, .111, .022, .005, Graphite);
            part.Box(.333, -.049, .287, .037, .008, .001, Glow);
            foreach (double x in new double[] { .372, .393 }) part.FrontDisk(x, -.049, .287, .006, .003, Silver, 16);
            part.Save(root, "Frame and controls");
        }

        public static void Custom(Transform root, int index)
        {
            Clear(root);
            var part = new Part();
            part.Sample(Samples[Mathf.Clamp(index,0,Samples.Length-1)]);
            part.Save(root, "Size model " + (index+1));
            Part.Shadow(root, 1, 1);
        }

        static double DisplayWidth(int size) => size == 32 ? .73 : size == 27 ? .62 : .55;

        public static void Monitor(Transform root, int size, bool arm = false)
        {
            var part = new Part();
            double w = DisplayWidth(size);
            double depth = size == 32 ? .24 : size == 27 ? .22 : .18;
            double h = w*.5625, cy = .105+h/2;
            if (!arm)
            {
                part.Box(0, .004, 0, .232, .008, depth-.008, Black);
                part.Box(0, .0095, 0, .24, .009, depth, Steel);
                part.Box(0, .015, 0, .237, .003, depth-.003, Graphite);
                part.Box(0, .017, 0, .086, .002, .062, Black);
                part.Box(0, .0615, 0, .040, .087, .039, Graphite);
                part.Box(0, .0615, -.0196, .022, .081, .0008, Steel);
                part.Box(0, .061, .0196, .024, .021, .0008, Black);
                part.Save(root, "Monitor stand");
            }
            part.Box(0, cy, -.00775, w-.012, h-.012, .0195, Graphite);
            part.Box(0, cy, .006, w, h, .021, Black);
            part.Box(0, cy+.003, .017, w-.014, h-.020, .002, Screen);
            part.Box(0, .111, .0168, w-.002, .012, .0013, Graphite);
            part.Box(0, .111, .0178, .024, .002, .0004, Silver);
            part.Box(w/2-.014, .111, .0178, .004, .002, .0004, Glow);
            foreach (int sign in Sides) {
                part.Box(sign*w*.314, cy, -.0177, w*.20, .005, .0006, Steel);
                part.Box(sign*w*.314, cy+.01, -.0177, w*.20, .005, .0006, Steel);
            }
            part.Save(root, "Display " + size);
            if (!arm) Part.Shadow(root, .24, depth);
        }

        // Dedicated unrotated parent at (monitor.x,0,0) on the tabletop. Only
        // changing monitor size requires a rebuild; movement just adjusts poses.
        public static void BuildArm(Transform root, int size)
        {
            Clear(root);
            root.gameObject.layer = 8;
            var part = new Part();
            float cy = .105f + (float)DisplayWidth(size)*.28125f;
            void Save(string name, float y, Vector3 dimensions)
            {
                var hit = part.Save(root,name).gameObject.AddComponent<BoxCollider>();
                hit.center = Vector3.up*y;
                hit.size = dimensions;
            }

            part.Box(0,.002,0,.078,.004,.058,Black);
            part.Box(0,.009,0,.080,.010,.060,Steel);
            part.Box(0,.016,0,.078,.004,.058,Graphite);
            part.Box(0,.019,0,.046,.002,.046,Black);
            foreach (int side in Sides)
                part.Cylinder(side*.031,.019,0,.004,.002,Silver,12);
            Save("Arm clamp",.01f,new Vector3(.08f,.02f,.06f));

            part.Box(0,.01+cy*.5,0,.036,cy-.02,.038,Graphite);
            part.Box(0,.030,0,.040,.020,.040,Black);
            part.Box(0,.042,0,.040,.004,.040,Steel);
            part.Box(0,cy*.5,0.0195,.014,cy-.10,.001,Steel);
            part.SideDisk(0,cy,0,.020,.036,Black);
            foreach (int side in Sides)
            {
                part.SideDisk(side*.0185,cy,0,.014,.001,Steel);
                part.SideDisk(side*.0195,cy,0,.006,.001,Silver,12);
            }
            Save("Arm column",.02f+cy*.5f,new Vector3(.04f,cy,.04f));

            // Unit length about Z=0. Scaling the child also scales the collider.
            part.Box(0,cy,0,.034,.036,1,Graphite);
            part.Box(0,cy+.019,0,.029,.002,.90,Steel);
            part.Box(0,cy-.019,0,.028,.002,.88,Black);
            foreach (int side in Sides)
            {
                part.Box(side*.01825,cy,0,.0025,.022,.67,Steel);
                part.Box(side*.01975,cy,.28,.0005,.006,.055,Mint);
            }
            Save("Arm rail",cy,new Vector3(.04f,.04f,1));
        }

        public static void PositionArm(Transform root, float armZ, float monitorZ)
        {
            if (!root || root.childCount < 3) return;
            root.GetChild(0).localPosition = root.GetChild(1).localPosition = new Vector3(0,0,armZ);
            Transform rail = root.GetChild(2);
            float span = Mathf.Abs(armZ-monitorZ);
            // Never send a singular transform to the physics engine.
            bool visible = span > .00001f;
            if (rail.gameObject.activeSelf != visible) rail.gameObject.SetActive(visible);
            if (!visible) return;
            rail.localPosition = new Vector3(0,0,(armZ+monitorZ)*.5f);
            rail.localScale = new Vector3(1,1,span);
        }

        public static void BuildPC(Transform root, int model, int vesa=0)
        {
            if (model == 1)
            {
                RepkaPi(root);
                if (vesa != 0) BoardMount(root, vesa);
            }
            else if (model == 2) MiniItx(root);
            else Computer(root);
        }

        // Illustrative open adapter. In the PCB frame the display back is at y=-11 mm.
        // Leave the components visible and the monitor support clear.
        static void BoardMount(Transform root, int pitch)
        {
            var p = new Part();
            double r=pitch*.0005;
            foreach (int side in Sides)
            {
                p.Box(0,-.0095,side*r,2*r+.012,.003,.012,Graphite);
                p.Box(side*r,-.0095,0,.012,.003,2*r-.012,Graphite);
                p.Box(0,-.007,side*.0245,2*r+.004,.002,.009,Steel);
                foreach(int row in Sides)
                {
                    p.Cylinder(side*r,-.007,row*r,.004,.002,Silver,16);
                    p.Box(side*r,-.00595,row*r,.004,.0002,.0009,Black);
                    p.Cylinder(side*.029-.010,-.002,row*.0245-.0015,.0029,.008,0xCE9A53,12);
                }
            }
            p.Save(root,"VESA "+pitch);
        }

        static void Computer(Transform root)
        {
            var part = new Part();
            // Framed front panel with recessed turbines.
            foreach (double x in new double[] { -.082, .082 }) foreach (double z in new double[] { -.176, .176 })
                part.Box(x, .012, z, .036, .024, .05, Black);
            part.Box(0, .231, -.010, .20, .423, .419, Graphite);
            part.Box(0, .231, .201, .217, .423, .022, Black);
            foreach (double x in new double[] { -.101, .101 }) part.Box(x, .231, .214, .015, .422, .012, Graphite);
            foreach (double y in new double[] { .105, .232, .359 }) {
                part.FrontDisk(0, y, .213, .062, .002, Steel, 40);
                part.FrontDisk(0, y, .2145, .059, .002, Glow, 40);
                part.FrontDisk(0, y, .216, .054, .002, Black, 40);
                for (int i = 0; i<9; i++) {
                    double a = i*2*Math.PI/9;
                    part.Box(.032*Math.Cos(a), y+.032*Math.Sin(a), .217, .035, .013, .002,
                            i%3==0 ? 0x466969 : 0x354B52, 0, 0, a+.36);
                }
                part.FrontDisk(0, y, .218, .019, .002, Graphite);
                part.FrontDisk(0, y, .219, .009, .0015, Glow, 20);
            }
            part.Box(0, .4455, 0, .219, .007, .44, Graphite);
            part.Box(0, .447, -.018, .16, .0045, .328, Steel);
            for (int i = 0; i<16; i++)
                part.Box(0, .4495, -.177+i*.019, .144, .001, .008, Black);
            foreach (double x in new double[] { -.05, -.027 }) part.Box(x, .4494, .183, .015, .0012, .006, Black);
            part.Cylinder(.056, .4495, .182, .011, .001, Glow, 20);
            part.Save(root, "Tower and intake");

            // Left viewing window, cooling fan, memory and graphics card.
            part.Box(-.101, .248, -.009, .004, .373, .385, 0x17252E);
            part.Box(-.104, .282, -.065, .003, .257, .231, 0x263941);
            part.SideDisk(-.106, .322, -.097, .064, .002, Glow, 32);
            part.SideDisk(-.107, .322, -.097, .060, .002, Black, 32);
            for (int i = 0; i<8; i++) {
                double a = Math.PI*i/4;
                part.Box(-.108, .322+.035*Math.Cos(a), -.097+.035*Math.Sin(a), .002, .039, .016, Steel, 0, a+.32);
            }
            part.SideDisk(-.109, .322, -.097, .019, .002, Graphite);
            for (int i = 0; i<3; i++) part.Box(-.107, .324, .008+i*.018, .006, .116, .009, Glow);
            part.Box(-.106, .184, -.038, .006, .046, .289, Steel);
            part.Box(-.109, .185, -.04, .002, .007, .244, Glow);
            part.Box(-.106, .067, -.01, .007, .092, .408, Graphite);
            foreach (int sign in Sides) {
                part.Box(-.106, .236, sign*.204-.005, .008, .421, .021, Black);
                foreach (double y in new double[] { .044, .418 }) part.SideDisk(-.109, y, sign*.203-.005, .004, .002, Silver, 12);
            }
            part.Box(.1045, .229, -.009, .010, .419, .413, Steel);
            for (int i = 0; i<8; i++) part.Box(.1095, .158+.025*i, .151, .001, .012, .044, Black);
            part.Save(root, "Window and internal components");
            Part.Shadow(root, .22, .44);
        }

        static void Keyboard(Transform root)
        {
            var part = new Part();
            // Full-size six-row layout. Widths are expressed in keyboard units.
            part.Box(0, .005, 0, .434, .010, .144, Graphite);
            part.Box(0, .012, 0, .44, .012, .15, 0xCBCFCB);
            part.Box(0, .018, 0, .437, .006, .147, Ice);
            part.Box(0, .021, 0, .426, .002, .132, 0x899695);
            part.Save(root, "Keyboard tray");
            const double unit = .0186;
            void Row(double x, double z, int accent, int special, params double[] keys)
            {
                for (int i = 0; i < keys.Length; i++)
                {
                    double size = keys[i];
                    if (size < 0) { x -= size * unit; continue; }
                    double w = size * unit, cx = x + w / 2;
                    int mask = 1 << i;
                    int c = (accent & mask) != 0 ? Mint : (special & mask) != 0 ? 0xBDC9CB : 0xFAFAF5;
                    part.Box(cx, .024, z, w-.0012, .006, .0174, 0xC6CDCC);
                    part.Box(cx, .028, z, w-.0025, .005, .016, c);
                    if (size < 3) part.Box(cx-.002, .0307, z-.002, .003, .0004, .0014, 0x546773);
                    x += w;
                }
            }

            // Key masks select mint and cool grey caps. Negative widths leave gaps.
            Row(-.207, -.054, 1, 0, 1,-1, 1,1,1,1,-.5, 1,1,1,1,-.5, 1,1,1,1);
            Row(-.207, -.026, 0, 1 << 13, 1,1,1,1,1,1,1,1,1,1,1,1,1,2);
            Row(-.207, -.006, 0, 1 | (1 << 13), 1.5,1,1,1,1,1,1,1,1,1,1,1,1,1.5);
            Row(-.207, .014, 1 << 12, 1, 1.75,1,1,1,1,1,1,1,1,1,1,1,2.25);
            Row(-.207, .034, 0, 1 | (1 << 11), 2.25,1,1,1,1,1,1,1,1,1,1,2.75);
            Row(-.207, .054, 0, 0xf7, 1.25,1.25,1.25,6.25,1.25,1.25,1.25,1.25);
            foreach (double z in new double[] { -.054, -.026, -.006, .054 })
                Row(.078, z, z == .054 ? 7 : 0, 0, 1,1,1);
            Row(.078 + unit, .034, 1, 0, 1);
            foreach (double z in new double[] { -.026, -.006, .014, .034 })
                Row(.138, z, 0, 8, 1,1,1,1);
            Row(.138, .054, 0, 0, 2,1,1);
            foreach (double x in new double[] { .147, .163, .179 }) part.Cylinder(x, .0225, -.054, .002, .002, Teal, 12);
            part.Cylinder(.201, .025, -.054, .009, .008, Graphite, 24);
            part.Cylinder(.201, .029, -.054, .0075, .002, Silver, 24);
            part.Save(root, "Keycaps and dial");
            Part.Shadow(root, .44, .15);
        }

        static void Mouse(Transform root)
        {
            var part = new Part();
            part.Ball(0, .011, 0, .066, .022, .112, Graphite);
            part.Ball(0, .019, .005, .068, .035, .105, 0xD6DEDC);
            part.Ball(0, .020, .008, .067, .034, .099, Ice);
            foreach (int sign in Sides) part.Ball(.015*sign, .022, -.024, .033, .023, .067, 0xF9FAF6);
            part.Ball(0, .029, -.025, .009, .013, .027, Black);
            part.SideDisk(0, .033, -.025, .008, .006, Teal);
            part.Box(0, .037, .025, .009, .001, .003, Teal);
            part.Box(-.033, .018, -.005, .002, .004, .021, Steel);
            part.Save(root, "Mouse body");
            Part.Shadow(root, .068, .115);
        }

        static void Studio(Transform root)
        {
            var part = new Part();
            const int plaster = 0xEAE5DC, chalk = 0xFAF7ED, oak = 0xC59265, bark = 0x7E5D43;
            part.Box(0, .749, -1.082, 4.84, 3.006, .064, plaster);
            foreach (int s in Sides) part.Box(s*2.43, .749, 1, .06, 3.006, 4.2, 0xE0DDD4);
            part.Box(0, -.70, -1.038, 4.8, .104, .024, chalk);
            int[] planks = { 0xCFAB87, 0xD8B793, 0xD5B48D, 0xE4C29F };
            for (int i = 0; i<23; i++) {
                double z = -.96+i*.18;
                part.Box(0, -.775, z, 4.8, .046, .18, planks[i%4]);
                part.Box((-1+i%3)*1.13, -.752, z, .002, .0003, .18, 0xAF9173);
            }
            // Woven rug with two border stripes.
            part.Box(0, -.751, .233, 1.53, .002, 1.43, 0xB7B6A8);
            foreach (int s in Sides) {
                part.Box(s*.73, -.750, .233, .018, .001, 1.43, 0x969F93);
                part.Box(s*.70, -.750, .233, .006, .001, 1.43, 0x969F93);
                part.Box(s*.505, -.750, .006, .119, .001, .568, 0x848D83);
            }
            // Bright window and a low-contrast distant skyline.
            part.Box(-1.14, .91, -1.032, 1.87, 1.61, .045, 0xD9EDF0);
            part.Box(-1.14, .312, -1.004, 1.86, .403, .012, 0xF9F1DD);
            for (int i = 0; i<12; i++) {
                double h = .07+(i*17%11)*.024;
                part.Box(-1.99+i*.154, .11+h/2, -.99, .155, h, .012, i%2!=0 ?0xC5D6D6:0xD4DEDE);
            }
            foreach (double x in new double[] { -2.08, -1.45, -.82, -.19 }) part.Box(x, .91, -.964, .044, 1.63, .068, chalk);
            foreach (double y in new double[] { .108, .86, 1.71 }) part.Box(-1.135, y, -.957, 1.94, .048, .083, chalk);
            part.Box(-1.135, .076, -.931, 2, .044, .229, chalk);
            part.Save(root, "Studio and window", studio: true);

            // Graphic print, dark oak frame and warm paper mat.
            part.Box(.39, .722, -1.017, .615, .848, .059, bark);
            part.Box(.39, .722, -.984, .589, .822, .012, chalk);
            part.Box(.39, .722, -.974, .495, .730, .01, 0xEDDAC1);
            part.FrontDisk(.462, .838, -.965, .120, .008, 0xED8757, 48);
            part.FrontDisk(.33, .555, -.957, .181, .009, 0x6DAFA2, 48);
            part.Box(.33, .465, -.951, .362, .19, .008, 0x6DAFA2);
            part.FrontDisk(.481, .506, -.943, .149, .01, 0x28645F, 48);
            part.Box(.481, .436, -.937, .298, .148, .008, 0x28645F);
            part.Box(.39, .390, -.928, .495, .068, .011, 0x163C40);
            part.Save(root, "Framed print", studio: true);

            // Small sideboard and books, clear of the main working volume.
            part.Box(1.364, -.377, -.763, .925, .526, .414, oak);
            part.Box(1.364, -.10, -.763, .96, .04, .44, 0xD6AB7E);
            foreach (int s in Sides) {
                part.Box(1.364+.23*s, -.38, -.55, .454, .502, .024, 0xC49262);
                part.FrontDisk(1.364+.042*s, -.337, -.529, .011, .018, Graphite, 16);
                foreach (double z in new double[] { -.636, -.881 }) part.Cylinder(1.364+s*.372, -.695, z, .024, .114, bark, 14);
            }
            int[] books = { Teal, Ice, bark, 0xDEA472, Graphite };
            for (int i = 0; i<5; i++) {
                double h = .178+(i*7%5)*.02;
                part.Box(1.42+i*.045, h/2-.08, -.738, .042, h, .156, books[i]);
                part.Box(1.42+i*.045, h-.117, -.659, .029, .006, .004, chalk);
            }
            part.Ball(1.132, .026, -.748, .177, .212, .177, 0xDFD8C8);
            part.Cylinder(1.132, .127, -.748, .038, .078, 0xDFD8C8);
            part.Cylinder(1.132, .165, -.748, .031, .004, bark);
            part.Save(root, "Sideboard", studio: true);

            // A potted plant on a low stand. Leaves point radially from the stem.
            int[] leaves = { 0x39755D, 0x4E9269, 0x216B59, 0x6FA16D };
            double px = -.975, pz = -.485;
            for (int i = 0; i<3; i++) {
                double a = i*2*Math.PI/3;
                part.Cylinder(px+.106*Math.Cos(a), -.603, pz+.106*Math.Sin(a), .018, .298, bark, 12);
            }
            part.Cylinder(px, -.455, pz, .162, .024, oak);
            part.Cylinder(px, -.315, pz, .132, .256, 0xF1E9D7);
            part.Cylinder(px, -.197, pz, .14, .037, 0xFAF3E2);
            part.Cylinder(px, -.18, pz, .123, .012, 0x654838);
            part.Cylinder(px, .046, pz, .014, .47, 0x446855, 12);
            for (int i = 0; i<12; i++) {
                double a = i*2.4, y = -.086+i*.034;
                double r = .123-.045*i/11;
                int c = leaves[i%4];
                part.Box(px+r*.45*Math.Cos(a), y, pz+r*.45*Math.Sin(a), r, .009, .01, 0x427458, -a, 0, .38);
                part.Box(px+r*Math.Cos(a), y+.045, pz+r*Math.Sin(a), .161-i*.004, .02, .075, c, -a, 0, .5);
                part.Ball(px+r*Math.Cos(a), y+.047, pz+r*Math.Sin(a), .089, .066, .095, c);
            }
            part.Save(root, "Plant", studio: true);
        }

    }
}
