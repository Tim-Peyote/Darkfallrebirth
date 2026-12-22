using Darkfall.Core;
using Darkfall.World;
using UnityEngine;

namespace Darkfall.Gameplay
{
    // One projected gate per logical threshold. The arch and the moving panels are
    // drawn in the same coordinate system as the two wall cheeks.
    internal sealed class VaultGate : MonoBehaviour
    {
        private const float Spring = 1.14f;
        private const float Rise = .61f;
        private const float Band = .225f;
        private const int Blocks = 13;
        private readonly DungeonView.StoneMesh shape = new DungeonView.StoneMesh();
        private Vector2 axis, normal;
        private float radius;
        private Rect leaf, stone;
        private Mesh frameMesh, panelMesh, pierMesh;
        private Material surface, pierSurface;
        private Renderer panels;
        private Color stoneColor;
        private Color metal = Color.white;
        private float fraction;
        private bool vertical;

        internal void Initialize(DungeonData data, DungeonArchitectureFeature socket, DungeonVisualProfile profile)
        {
            vertical = socket.Vertical;
            axis = vertical ? Vector2.up : Vector2.right;
            normal = vertical ? Vector2.right : Vector2.up;
            radius = Mathf.Min(1.09f, socket.Width * .5f - .125f);
            var point = socket.Position;
            transform.position = IsoWorld.Project(point) + Vector2.up * data.BoundaryHeight(point);
            leaf = DungeonView.Panel(profile.Chapter % 5, 3, 2, .008f);
            stone = DungeonView.Panel(5, 3, 2, .012f);
            stoneColor = Color.Lerp(new Color(.36f,.31f,.29f),profile.WallTint,.32f);
            surface = new Material(DarkfallRenderMaterials.SpriteLit)
                { mainTexture = Resources.Load<Texture2D>("Art/GateLeaves") };
            var order = IsoWorld.SortingOrder(point, 1004);
            var frame = Part("Dressed arch", order+1, out frameMesh);
            panels = Part("Sliding leaves", order, out panelMesh);
            panelMesh.MarkDynamic();
            Frame(socket.Width * .5f);
            shape.Write(frameMesh);
            var occlusion = GetComponentInParent<ArchitectureOcclusionFade>();
            var jambs = Part("Carved springers", order + 2, out pierMesh);
            pierSurface = new Material(DarkfallRenderMaterials.SpriteLit)
                { mainTexture = Resources.Load<Texture2D>("Art/VaultPiers") };
            jambs.sharedMaterial = pierSurface;
            shape.Clear();
            var carved = DungeonView.Panel(profile.Chapter % 5, 5, 1, .003f);
            var tint = Color.Lerp(Color.white, profile.DecorTint, .57f);
            for (int side = -1; side <= 1; side += 2)
            {
                var basePoint = Point(side * (socket.Width * .5f + .11f), -.168f, .036f);
                var capital = basePoint + Vector2.up * 2.19f;
                var extent = Vector2.right * .395f;
                shape.Quad(capital - extent, capital + extent, basePoint + extent, basePoint - extent,
                    carved, tint, new Color(tint.r * .66f, tint.g * .66f, tint.b * .66f));
            }
            shape.Write(pierMesh);
            if (occlusion != null)
            {
                occlusion.Register(point, frame);
                occlusion.Register(point, jambs);
                occlusion.Register(point, panels);
                var allowance = Vector2.one * 1.01f;
                occlusion.DiscoverWith(frame,point-allowance,point+allowance);
                occlusion.DiscoverWith(jambs,point-allowance,point+allowance);
                occlusion.DiscoverWith(panels,point-allowance,point+allowance);
            }
            SetOpen(0);
        }

        private Renderer Part(string label, int order, out Mesh mesh)
        {
            var part = new GameObject(label);
            part.transform.SetParent(transform,false);
            mesh = new Mesh { name = label };
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = part.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = surface;
            renderer.sortingOrder = order;
            return renderer;
        }

        private Vector2 Point(float along, float height, float forward = 0f) =>
            IsoWorld.Project(axis * along + normal * forward) + Vector2.up * height;

        private Vector2 Arch(float angle, float extra, float forward) =>
            Point(Mathf.Cos(angle) * (radius + extra), Spring + Mathf.Sin(angle) * (Rise + .78f*extra), forward);

        private Color Tone(float factor) =>
            new Color(stoneColor.r*factor,stoneColor.g*factor,stoneColor.b*factor,1f);

        private void Frame(float halfWidth)
        {
            var edge = new Rect(stone.x+.01f,stone.y+.025f,.09f,.12f);
            var dark = Tone(.28f);
            // The threshold slab lies flush with the actual collision socket.
            shape.Quad(Point(-halfWidth,.009f,-.21f),Point(halfWidth,.009f,-.21f),
                Point(halfWidth,.009f,.2f),Point(-halfWidth,.009f,.2f),stone,Tone(.58f),Tone(.82f));
            for (int side = -1; side <= 1; side+=2)
            {
                float inner = side * radius;
                float outer = side * Mathf.Max(halfWidth+.04f,radius+Band);
                shape.Quad(Point(outer,Spring,.11f),Point(outer,Spring,-.21f),Point(outer,0,-.21f),
                    Point(outer,0,.11f),edge,Tone(.59f),dark);
                shape.Quad(Point(inner,Spring,.11f),Point(inner,Spring,-.21f),Point(inner,0,-.21f),
                    Point(inner,0,.11f),edge,Tone(.47f),dark);
                for (int block=0;block<5;block++)
                {
                    float y=Spring*block/5f, z=Spring*(block+1)/5f;
                    float lip=block==0 || block==4 ? .065f : 0f;
                    float left=inner-side*lip*.35f, right=outer+side*lip;
                    float front=.11f+lip;
                    shape.Quad(Point(left,z,front),Point(right,z,front),Point(right,y,front),
                        Point(left,y,front),edge,Tone(.95f),Tone(.51f));
                    shape.Quad(Point(left,z,front),Point(right,z,front),Point(right,z-.024f,front),
                        Point(left,z-.024f,front),edge,Tone(1.29f),Tone(.92f));
                    shape.Quad(Point(left,y+.02f,front),Point(right,y+.02f,front),Point(right,y,front),
                        Point(left,y,front),edge,Tone(.45f),dark);
                    if (lip>0)
                        shape.Quad(Point(left,z,front),Point(right,z,front),Point(right,z,-.17f),
                            Point(left,z,-.17f),edge,Tone(1.02f),Tone(.68f));
                }
            }

            // Continuous dark intrados, stone wedges, inset joints and a proud keystone.
            for (int block=0; block<Blocks; block++)
            {
                float a=block*Mathf.PI/Blocks, b=(block+1)*Mathf.PI/Blocks;
                bool key=block==Blocks/2;
                float width=key ? Band+.073f : Band;
                float depth=key ? .17f : .11f;
                shape.Quad(Arch(a,0,-.21f),Arch(b,0,-.21f),Arch(b,0,depth),Arch(a,0,depth),edge,dark,Tone(.43f));
                shape.Quad(Arch(a,width,-.21f),Arch(b,width,-.21f),Arch(b,width,depth),Arch(a,width,depth),
                    edge,Tone(.56f),Tone(.91f));
                shape.Quad(Arch(a,width,depth),Arch(b,width,depth),Arch(b,0,depth),Arch(a,0,depth),
                    edge,Tone(key ? 1.36f : .97f),Tone(.55f));
                shape.Quad(Arch(a,width,depth),Arch(a+.017f,width,depth),Arch(a+.017f,0,depth),Arch(a,0,depth),
                    edge,dark,dark);
                shape.Quad(Arch(a,width,depth),Arch(b,width,depth),Arch(b,width-.035f,depth),
                    Arch(a,width-.035f,depth),edge,Tone(1.42f),Tone(1f));
            }
        }

        public void SetTint(Color color)
        {
            if (color == metal) return;
            metal = color;
            SetOpen(fraction);
        }

        public void SetOpen(float value)
        {
            fraction = Mathf.Clamp01(value);
            panels.enabled = fraction < .995f;
            if (!panels.enabled) return;
            shape.Clear();
            float travel = Mathf.SmoothStep(0f,1f,fraction);
            // Slide each panel behind its jamb. Sample a moving UV window at a
            // constant texel density instead of shrinking the artwork during travel.
            const int strips=16;
            for (int side=-1;side<=1;side+=2)
            for (int i=0;i<strips;i++)
            {
                float a=Mathf.Lerp(travel,1f,i/(float)strips);
                float b=Mathf.Lerp(travel,1f,(i+1f)/strips);
                float left=side<0 ? -b : a, right=side<0 ? -a : b;
                float y0=Spring+Rise*Mathf.Sqrt(Mathf.Max(0,1-left*left));
                float y1=Spring+Rise*Mathf.Sqrt(Mathf.Max(0,1-right*right));
                float u0=leaf.x + leaf.width * (.5f+(left-side*travel)*.5f);
                float u1=leaf.x + leaf.width * (.5f+(right-side*travel)*.5f);
                var uv=new Rect(u0,leaf.y,u1-u0,leaf.height);
                shape.Quad(Point(left*radius,y0),Point(right*radius,y1),Point(right*radius,0),Point(left*radius,0),
                    uv,metal,metal,0,y0/(Spring+Rise),y1/(Spring+Rise));
            }
            shape.Write(panelMesh);
        }

        private void OnDestroy()
        {
            if (panelMesh != null) Destroy(panelMesh);
            if (frameMesh != null) Destroy(frameMesh);
            if (pierMesh != null) Destroy(pierMesh);
            if (pierSurface != null) Destroy(pierSurface);
            if (surface != null) Destroy(surface);
        }
    }
}
