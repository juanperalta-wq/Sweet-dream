using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;

namespace SweetDream.LevelDesign
{
    public sealed class FactoryMapLayout : ScriptableObject
    {
        [Serializable]
        public sealed class Room
        {
            public string name;
            public Vector2 position;
            public Vector2 size;
            public bool highCeiling;
            public Rect Area => new(position, size);
        }

        public enum Side { South, North, West, East }

        [Serializable]
        public sealed class Opening
        {
            public string name;
            public int room;
            public Side side;
            [Range(0, 1)] public float along;
            public bool window;
            public bool doubleDoor;
            public float windowWidth = 2;
            public float sill = 2.8f;
            public float head = 4.4f;
        }

        public Vector2 footprint = new(60, 40);
        public float wallHeight = 6;
        public float productionHeight = 8;
        public float outsideWall = 0.30f;
        public float insideWall = 0.15f;
        public float floorThickness = 0.20f;
        public float ceilingThickness = 0.20f;
        public float doorWidth = 1;
        public float doubleDoorWidth = 2;
        public float doorHeight = 2.4f;
        public bool ceilings = true;
        public bool colliders = true;
        public bool columns = true;
        public bool markers = true;
        public bool separateSouthWings = true;
        public Material outsideMaterial, insideMaterial, floorMaterial, ceilingMaterial, columnMaterial;
        public Material doorMarker, windowMarker, spawnMarker, exitMarker;

        public Room[] rooms =
        {
            R("01_Recepcion", .30f, .30f, 10, 8),
            R("02_Oficinas_Administrativas", .30f, 18.10f, 8, 6),
            R("03_Sala_Seguridad", .30f, 11.95f, 8, 6),
            R("04_Taller_Peluches", 8.75f, 31.70f, 14, 8),
            R("05_Sala_Pintura", 22.90f, 31.70f, 12, 8),
            R("06_Produccion", 11.40f, 11.95f, 28, 16, true),
            R("07_Almacen_Materia_Prima", 39.55f, 31.70f, 12, 8),
            R("08_Mantenimiento", 51.70f, 31.70f, 8, 8),
            R("09_Empaquetado", 39.55f, 11.95f, 8, 16),
            R("10_Almacen_Producto_Terminado", 47.70f, 11.95f, 12, 16),
            R("11_Vestidores", 14, .30f, 8, 6),
            R("12_Banos", 22.15f, .30f, 6, 6),
            R("13_Carga_Descarga", 43.70f, .30f, 16, 8)
        };

        public Opening[] openings =
        {
            D("Entrada exterior", 0, Side.South, .50f, true),
            D("Recepción a pasillo sur", 0, Side.North, .65f, true),
            D("Recepción a servicios", 0, Side.East, .65f),
            D("Oficinas a pasillo oeste", 1, Side.East, .45f),
            D("Seguridad a pasillo oeste", 2, Side.East, .45f),
            D("Seguridad a oficinas", 2, Side.North, .55f),
            D("Taller a pasillo norte", 3, Side.South, .35f, true),
            D("Taller a pintura", 3, Side.East, .55f),
            D("Pintura a pasillo norte", 4, Side.South, .55f, true),
            D("Producción a pasillo sur", 5, Side.South, .28f, true),
            D("Producción a pasillo norte", 5, Side.North, .72f, true),
            D("Producción a pasillo oeste", 5, Side.West, .53f),
            D("Producción a empaquetado", 5, Side.East, .52f, true),
            D("Materia prima a pasillo norte", 6, Side.South, .38f, true),
            D("Mantenimiento a pasillo norte", 7, Side.South, .50f),
            D("Empaquetado a producto terminado", 8, Side.East, .52f, true),
            D("Empaquetado a pasillo sur", 8, Side.South, .48f),
            D("Empaquetado a pasillo norte", 8, Side.North, .50f),
            D("Producto terminado a carga", 9, Side.South, .53f, true),
            D("Producto terminado a pasillo norte", 9, Side.North, .60f),
            D("Vestidores a servicios", 10, Side.North, .50f),
            D("Baños a servicios", 11, Side.North, .50f),
            D("Carga a pasillo sur", 12, Side.North, .65f, true),
            D("Salida de carga", 12, Side.South, .65f, true),
            W("Recepción fachada", 0, Side.South, .21f),
            W("Oficinas fachada", 1, Side.West, .52f),
            W("Seguridad a pasillo", 2, Side.East, .79f, 1.1f),
            W("Taller fachada", 3, Side.North, .5f),
            W("Pintura fachada", 4, Side.North, .5f),
            W("Materia prima fachada", 6, Side.North, .52f),
            W("Producto terminado fachada", 9, Side.East, .65f),
            W("Carga fachada", 12, Side.South, .28f)
        };

        private static Room R(string name, float x, float z, float w, float d, bool high = false) =>
            new() { name = name, position = new(x, z), size = new(w, d), highCeiling = high };

        private static Opening D(string name, int room, Side side, float along, bool wide = false) =>
            new() { name = name, room = room, side = side, along = along, doubleDoor = wide };

        private static Opening W(string name, int room, Side side, float along, float width = 2) =>
            new() { name = name, room = room, side = side, along = along, window = true, windowWidth = width };
    }

    internal sealed class FactoryPlan
    {
        internal const int Outside = -1;
        internal const int Corridors = -2;
        internal const int Shared = -3;
        internal readonly struct Solid
        {
            public readonly Vector3 min, max;
            public readonly int room;
            public readonly string name, group;
            public readonly int direction;

            public Solid(Vector3 min, Vector3 max, int room, string name, string group, int direction = -1)
            {
                this.min = min; this.max = max; this.room = room;
                this.name = name; this.group = group; this.direction = direction;
            }

            public bool Contains(Vector3 point) => point.x > min.x && point.x < max.x &&
                point.y > min.y && point.y < max.y && point.z > min.z && point.z < max.z;
        }

        internal readonly FactoryMapLayout layout;
        internal readonly List<string> dimensions = new(), overlaps = new(), connectivity = new();
        internal readonly List<string> links = new();
        internal readonly List<Solid> structure = new(), cuts = new(), floors = new(), ceilings = new();
        internal readonly List<(FactoryMapLayout.Opening opening, Solid cut, Vector3 center, Vector3 normal)> apertures = new();
        internal float wallArea, exteriorArea, roomArea, circulationArea, columnArea;
        internal float Length => layout.footprint.x;
        internal float Depth => layout.footprint.y;
        internal bool Valid => dimensions.Count + overlaps.Count + connectivity.Count == 0;
        internal Vector3 Center(int room) => At(layout.rooms[room].Area.center);
        internal static Vector3 At(Vector2 p) => new(p.x, 0, p.y);
        internal Vector3 Spawn => Center(0);
        internal Vector3 Exit => apertures.Find(a => a.opening.name == "Salida de carga").center +
            Vector3.forward * 1.1f;

        internal FactoryPlan(FactoryMapLayout layout)
        {
            this.layout = layout;
            CheckRooms();
            if (dimensions.Count + overlaps.Count > 0)
                return;
            BuildSolids();
            if (dimensions.Count > 0)
                return;
            CheckPaths();
            Measure();
        }

        private void CheckRooms()
        {
            var l = layout;
            float[] values = { Length, Depth, l.wallHeight, l.productionHeight, l.outsideWall,
                l.insideWall, l.floorThickness, l.ceilingThickness, l.doorWidth, l.doubleDoorWidth, l.doorHeight };
            if (values.Any(v => !float.IsFinite(v) || v < .05f || v > 150) || Length < 4 || Depth < 4 ||
                l.productionHeight < l.wallHeight || l.doorHeight + .10f > l.wallHeight ||
                l.doorHeight < 1.90f || l.doorWidth < .75f || l.doubleDoorWidth < l.doorWidth ||
                2 * l.outsideWall >= Mathf.Min(Length, Depth))
                dimensions.Add("Dimensiones generales, espesores o altura de puertas fuera del intervalo válido.");
            if (l.rooms == null || l.rooms.Length != 13)
            {
                dimensions.Add("La distribución requiere las 13 salas de la fábrica.");
                return;
            }
            var exterior = new Rect(l.outsideWall, l.outsideWall, Length - 2*l.outsideWall, Depth - 2*l.outsideWall);
            for (int i = 0; i < l.rooms.Length; i++)
            {
                var room = l.rooms[i];
                var a = room.Area;
                if (string.IsNullOrWhiteSpace(room.name) || !float.IsFinite(a.xMin + a.yMin + a.width + a.height) ||
                    a.width < 2 || a.height < 2 || a.xMin < exterior.xMin - .001f || a.yMin < exterior.yMin - .001f ||
                    a.xMax > exterior.xMax + .001f || a.yMax > exterior.yMax + .001f)
                    dimensions.Add($"Sala fuera de límites o inválida: {room.name}.");
                roomArea += a.width * a.height;
                for (int j = 0; j < i; j++)
                {
                    var b = l.rooms[j].Area;
                    float gapX = Mathf.Max(a.xMin - b.xMax, b.xMin - a.xMax);
                    float gapZ = Mathf.Max(a.yMin - b.yMax, b.yMin - a.yMax);
                    if (gapX < -.001f && gapZ < -.001f)
                        overlaps.Add($"{room.name} solapa {l.rooms[j].name}.");
                    else if ((gapX < -.001f && gapZ < l.insideWall - .001f) ||
                             (gapZ < -.001f && gapX < l.insideWall - .001f))
                        overlaps.Add($"{room.name} y {l.rooms[j].name} carecen de espacio para el tabique.");
                }
            }
        }

        private void BuildSolids()
        {
            var l = layout;
            float t = l.outsideWall;
            structure.Add(Box(0, 0, 0, Length, l.wallHeight, t, Outside, "Fachada sur", "Walls", 0));
            structure.Add(Box(0, 0, Depth-t, Length, l.wallHeight, Depth, Outside, "Fachada norte", "Walls", 0));
            structure.Add(Box(0, 0, t, t, l.wallHeight, Depth-t, Outside, "Fachada oeste", "Walls", 2));
            structure.Add(Box(Length-t, 0, t, Length, l.wallHeight, Depth-t, Outside, "Fachada este", "Walls", 2));

            for (int i = 0; i < l.rooms.Length; i++)
            {
                var room = l.rooms[i];
                var a = room.Area;
                float height = room.highCeiling ? l.productionHeight : l.wallHeight;
                foreach (FactoryMapLayout.Side side in Enum.GetValues(typeof(FactoryMapLayout.Side)))
                {
                    var line = Edge(a, side);
                    if (IsExterior(line))
                        continue;
                    var half = line.normal * l.insideWall;
                    Vector3 extension = Mathf.Abs(half.x) > 0 ? Vector3.forward : Vector3.right;
                    Vector3 p = line.from - extension * l.insideWall;
                    Vector3 q = line.to + extension * l.insideWall;
                    var lo = Vector3.Max(Vector3.Min(p, p + half), new Vector3(t, 0, t));
                    var hi = Vector3.Min(Vector3.Max(q, q + half), new Vector3(Length-t, 0, Depth-t));
                    structure.Add(new Solid(lo, hi + Vector3.up * height, i, side.ToString(), "Walls",
                        Mathf.Abs(half.x) > 0 ? 2 : 0));
                }
                floors.Add(Box(a.xMin,-l.floorThickness,a.yMin,a.xMax,0,a.yMax,i,"Losa","Floor"));
                var roof = room.highCeiling ? Rect.MinMaxRect(a.xMin-l.insideWall, a.yMin-l.insideWall,
                    a.xMax+l.insideWall, a.yMax+l.insideWall) : a;
                if (room.highCeiling)
                    ceilings.Add(Box(roof.xMin,height,roof.yMin,roof.xMax,height+l.ceilingThickness,roof.yMax,
                        i,"Cubierta alta","Ceiling"));
                else
                    ceilings.Add(Box(a.xMin,height,a.yMin,a.xMax,height+l.ceilingThickness,a.yMax,i,"Cubierta","Ceiling"));
                if (!l.columns || !room.highCeiling)
                    continue;
                foreach (float x in new[] { a.xMin + 1.2f, a.xMax - 1.2f })
                    foreach (float z in new[] { a.yMin + 2.8f, a.yMax - 2.8f })
                        structure.Add(Box(x-.2f,0,z-.2f,x+.2f,height,z+.2f,i,"Pilar estructural","Columns"));
                // These pilasters define the 2.50 m clear section of the west passage in the default plan.
                for (int p = 0; p < 2; p++)
                {
                    float z = Mathf.Lerp(a.yMin,a.yMax,p == 0 ? .20f : .80f);
                    float x = a.xMin - l.insideWall - .30f;
                    if (x > t)
                        structure.Add(Box(x,0,z-.2f,x+.4f,l.wallHeight,z+.2f,Corridors,"Pilastra oeste","Columns"));
                }
            }

            floors.Add(Box(0,-l.floorThickness,0,Length,0,Depth,Corridors,"Losa de circulación","Floor"));
            if (l.separateSouthWings)
            {
                var production = l.rooms[5].Area;
                float x = Snap(production.xMin + production.width * .81f);
                var divide = Rect.MinMaxRect(x,t,x+l.insideWall,production.yMin-l.insideWall);
                if (divide.height <= 0 || l.rooms.Any(room => room.Area.Overlaps(divide)))
                    dimensions.Add("La separación de las alas sur invade una sala. Reubica la sala o desactiva Separate South Wings.");
                else
                    structure.Add(Box(divide.xMin,0,divide.yMin,divide.xMax,l.wallHeight,divide.yMax,
                        Shared,"Separación entre alas sur","Walls",2));
            }
            ceilings.Add(Box(0,l.wallHeight,0,Length,l.wallHeight+l.ceilingThickness,Depth,Corridors,"Cubierta baja","Ceiling"));
            // A cut through the low ceiling keeps the production hall open up to its high roof.
            foreach (var roof in ceilings.Where(s => s.min.y > l.wallHeight+.001f).ToArray())
                ceilings.Add(Box(roof.min.x,l.wallHeight,roof.min.z,roof.max.x,l.wallHeight+l.ceilingThickness,
                    roof.max.z,Shared,"Hueco de cubierta","Cut"));

            if (l.openings == null)
            {
                dimensions.Add("Faltan las aberturas.");
                return;
            }
            foreach (var opening in l.openings)
                AddOpening(opening);
        }

        private void AddOpening(FactoryMapLayout.Opening opening)
        {
            var l = layout;
            if (opening.room < 0 || opening.room >= l.rooms.Length)
            {
                dimensions.Add($"Sala inválida para {opening.name}.");
                return;
            }
            var room = l.rooms[opening.room];
            var edge = Edge(room.Area, opening.side);
            float thickness = IsExterior(edge) ? l.outsideWall : l.insideWall;
            Vector3 tangent = (edge.to-edge.from).normalized;
            float length = Vector3.Distance(edge.from,edge.to);
            float width = opening.window ? opening.windowWidth : opening.doubleDoor ? l.doubleDoorWidth : l.doorWidth;
            float offset = Snap(length * opening.along);
            float sill = opening.window ? opening.sill : 0;
            float head = opening.window ? opening.head : l.doorHeight;
            if (!float.IsFinite(offset + width + sill + head) || width < .30f || sill < 0 || head <= sill ||
                head >= l.wallHeight || offset - width/2 < .10f || length - offset - width/2 < .10f)
            {
                dimensions.Add($"Abertura fuera de su muro o con dimensiones inválidas: {opening.name}.");
                return;
            }
            Vector3 p = edge.from + tangent * offset;
            Vector3 a = p - tangent * width/2;
            Vector3 b = p + tangent * width/2 + edge.normal * thickness;
            var cut = new Solid(Vector3.Min(a,b) - new Vector3(Mathf.Abs(edge.normal.x),0,Mathf.Abs(edge.normal.z))*.001f +
                Vector3.up*sill, Vector3.Max(a,b)+new Vector3(Mathf.Abs(edge.normal.x),0,Mathf.Abs(edge.normal.z))*.001f +
                Vector3.up*head, opening.room, opening.name, "Cut");
            if (cuts.Any(c => Intersects(c, cut)))
                dimensions.Add($"Aberturas superpuestas en {opening.name}.");
            cuts.Add(cut);
            apertures.Add((opening,cut,p+edge.normal*(thickness*.5f),edge.normal));
        }

        private bool IsExterior((Vector3 from, Vector3 to, Vector3 normal) edge)
        {
            float t = layout.outsideWall;
            Vector3 p = edge.from;
            return edge.normal.x < 0 && Near(p.x,t) || edge.normal.x > 0 && Near(p.x,Length-t) ||
                   edge.normal.z < 0 && Near(p.z,t) || edge.normal.z > 0 && Near(p.z,Depth-t);
        }

        private static (Vector3 from, Vector3 to, Vector3 normal) Edge(Rect a, FactoryMapLayout.Side side) => side switch
        {
            FactoryMapLayout.Side.South => (new(a.xMin,0,a.yMin),new(a.xMax,0,a.yMin),Vector3.back),
            FactoryMapLayout.Side.North => (new(a.xMin,0,a.yMax),new(a.xMax,0,a.yMax),Vector3.forward),
            FactoryMapLayout.Side.West => (new(a.xMin,0,a.yMin),new(a.xMin,0,a.yMax),Vector3.left),
            _ => (new(a.xMax,0,a.yMin),new(a.xMax,0,a.yMax),Vector3.right)
        };

        internal static float Snap(float value) => Mathf.Round(value*1000)/1000;
        internal static bool Near(float a,float b) => Mathf.Abs(a-b) < .001f;
        private static bool Intersects(Solid a,Solid b) => a.min.x < b.max.x-.001f && a.max.x > b.min.x+.001f &&
            a.min.y < b.max.y-.001f && a.max.y > b.min.y+.001f && a.min.z < b.max.z-.001f && a.max.z > b.min.z+.001f;
        internal static Solid Box(float x,float y,float z,float X,float Y,float Z,int room,string name,string group,int axis=-1) =>
            new(new(x,y,z),new(X,Y,Z),room,name,group,axis);

        private void CheckPaths()
        {
            const float radius = .28f;
            var grid = new FactoryCells(structure, cuts, false);
            var solidAreas = grid.AreasAt(1f);
            var obstacles = solidAreas.Select(a => a.rect).ToArray();
            if (apertures.Count(a => a.opening.name == "Salida de carga" && !a.opening.window) != 1)
                connectivity.Add("Falta una única abertura Salida de carga.");
            foreach (var aperture in apertures.Where(a => !a.opening.window))
            {
                Vector3 a = aperture.center - aperture.normal*.66f;
                Vector3 b = aperture.center + aperture.normal*.66f;
                Vector3 tangent = Vector3.Cross(Vector3.up, aperture.normal);
                bool clear = grid.ColumnIsClear(aperture.center,1.8f);
                for (int i = 0; i <= 12 && clear; i++)
                    foreach (float offset in new[] { -radius, 0, radius })
                        if (!grid.ColumnIsClear(Vector3.Lerp(a,b,i/12f)+tangent*offset,1.8f))
                            clear = false;
                if (!clear)
                    connectivity.Add($"Paso obstruido: {aperture.opening.name}.");
                else
                    links.Add(aperture.opening.name);
            }

            bool[,] Walkable(Rect? block)
            {
                const float cell = .15f;
                int nx = Mathf.CeilToInt(Length/cell), nz = Mathf.CeilToInt(Depth/cell);
                var walk = new bool[nx,nz];
                for (int x=0; x<nx; x++)
                for (int z=0; z<nz; z++)
                    walk[x,z] = (x+.5f)*cell > radius && (z+.5f)*cell > radius &&
                        (x+.5f)*cell < Length-radius && (z+.5f)*cell < Depth-radius;

                void Block(Rect obstacle)
                {
                    int x0 = Mathf.Max(0,Mathf.FloorToInt((obstacle.xMin-radius)/cell));
                    int z0 = Mathf.Max(0,Mathf.FloorToInt((obstacle.yMin-radius)/cell));
                    int x1 = Mathf.Min(nx,Mathf.CeilToInt((obstacle.xMax+radius)/cell));
                    int z1 = Mathf.Min(nz,Mathf.CeilToInt((obstacle.yMax+radius)/cell));
                    for (int x=x0;x<x1;x++)
                    for (int z=z0;z<z1;z++)
                    {
                        float px=(x+.5f)*cell, pz=(z+.5f)*cell;
                        float dx=px-Mathf.Clamp(px,obstacle.xMin,obstacle.xMax);
                        float dz=pz-Mathf.Clamp(pz,obstacle.yMin,obstacle.yMax);
                        if (dx*dx+dz*dz <= radius*radius)
                            walk[x,z]=false;
                    }
                }

                foreach (Rect rect in obstacles)
                    Block(rect);
                if (block.HasValue)
                    Block(block.Value);
                var visited = new bool[nx,nz];
                var queue = new Queue<Vector2Int>();
                void Enqueue(int x, int z)
                {
                    if (x<0 || z<0 || x>=nx || z>=nz || !walk[x,z] || visited[x,z])
                        return;
                    visited[x,z]=true;
                    queue.Enqueue(new(x,z));
                }
                Enqueue(Mathf.FloorToInt(Spawn.x/cell),Mathf.FloorToInt(Spawn.z/cell));
                while (queue.Count > 0)
                {
                    var p=queue.Dequeue();
                    Enqueue(p.x+1,p.y); Enqueue(p.x-1,p.y);
                    Enqueue(p.x,p.y+1); Enqueue(p.x,p.y-1);
                }
                return visited;
            }

            bool Reached(bool[,] visited, Vector3 p)
            {
                int x=Mathf.FloorToInt(p.x/.15f), z=Mathf.FloorToInt(p.z/.15f);
                return x>=0 && z>=0 && x<visited.GetLength(0) && z<visited.GetLength(1) && visited[x,z];
            }

            var reachable = Walkable(null);
            for (int i=0;i<layout.rooms.Length;i++)
                if (!Reached(reachable,Center(i)))
                    connectivity.Add($"Inaccesible desde recepción: {layout.rooms[i].name}.");
            if (!Reached(reachable,Exit))
                connectivity.Add("La salida de carga es inaccesible desde recepción.");
            var gate = apertures.Find(a => a.opening.name == "Producción a pasillo sur");
            if (gate.opening != null && !Reached(Walkable(Rect.MinMaxRect(gate.cut.min.x,gate.cut.min.z,
                    gate.cut.max.x,gate.cut.max.z)),Exit))
                connectivity.Add("Falta una ruta alternativa a la salida al cerrar el acceso sur de producción.");
        }

        private void Measure()
        {
            foreach (var (rect, solid) in new FactoryCells(structure,cuts,false).AreasAt(1f))
            {
                float area=rect.width*rect.height;
                if (solid.room == Outside)
                    exteriorArea+=area;
                else if (solid.group == "Columns")
                    columnArea+=area;
                else
                    wallArea+=area;
            }
            // Interior partitions sit outside the useful room rectangles. Pilasters and
            // columns consume a portion of otherwise usable room or circulation floor.
            circulationArea = Length*Depth - roomArea - exteriorArea - wallArea;
        }

        internal string Report()
        {
            var sb=new StringBuilder("# Sweet Dream · Validación del greybox\n\n");
            sb.AppendLine(FormattableString.Invariant($"Huella exterior **{Length:0.00} × {Depth:0.00} m** · **{Length*Depth:0.00} m²**. Origen suroeste (0, 0, 0)."));
            sb.AppendLine("\n| Sala | Ancho × fondo (m) | Área (m²) | X mín–máx (m) | Z mín–máx (m) | Altura (m) |");
            sb.AppendLine("|---|---:|---:|---:|---:|---:|");
            foreach (var room in layout.rooms)
            {
                var a=room.Area;
                sb.AppendLine(FormattableString.Invariant($"| {room.name} | {a.width:0.00} × {a.height:0.00} | {a.width*a.height:0.00} | {a.xMin:0.00}–{a.xMax:0.00} | {a.yMin:0.00}–{a.yMax:0.00} | {(room.highCeiling?layout.productionHeight:layout.wallHeight):0.00} |"));
            }
            sb.AppendLine(FormattableString.Invariant($"\nSalas **{roomArea:0.00} m²**. A cota de 1 m, fachada **{exteriorArea:0.00} m²**, tabiques **{wallArea:0.00} m²**, circulación y áreas auxiliares **{circulationArea:0.00} m²**. Las columnas ocupan **{columnArea:0.00} m²**, incluidos en salas y circulación. El área de circulación incluye los umbrales abiertos."));
            sb.AppendLine(Valid ? "\n**Validación superada.** Desde recepción se puede llegar a las 13 salas y a la salida. La salida sigue siendo alcanzable al bloquear el acceso sur de producción. Se usó una cuadrícula de 0.15 m y un radio de 0.28 m." : "\n**Se encontraron errores de validación.**");
            foreach (var error in dimensions.Concat(overlaps).Concat(connectivity))
                sb.AppendLine("- " + error);
            sb.AppendLine("\n## Aberturas transitables verificadas\n");
            foreach (var link in links)
                sb.AppendLine("- " + link);
            return sb.ToString();
        }
    }
}
