using System.Collections.Immutable;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Jump_Bruteforcer
{
    public enum VineDistance
    {
        FAR,
        CORNER,
        EDGE,
        INSIDE
    }
    public enum VineArrayIdx
    {
        VINELEFTFACINGRIGHT,
        VINELEFTFACINGLEFT,
        VINERIGHTFACINGRIGHT,
        VINERIGHTFACINGLEFT,
    }
    public class Map
    {
        private readonly ImmutableArray<Object> Objects;
        public ImageSource Bmp { get; init; }
        internal ImageSource? AppleFrameB { get; }
        public CollisionMap CollisionMap { get; init; }
        public const int WIDTH = 801, HEIGHT = 609;
        internal bool HasJtoolObjects => CollisionMap.HasVines || CollisionMap.Platforms.Count > 0 ||
            Objects.Any(o => o.CollisionType is CollisionType.GravityArrowUp or CollisionType.GravityArrowDown);
        public bool hasPlayerStart { get; init; } = false;
        public (int, int) PlayerStart { get; init; }
        public bool hasWarp { get; init; } = false;
        public (int, int) Warp { get; init; }
        


        public Map(List<Object> objects)
        {
            List<Object> platforms = new();
            foreach (Object obj in objects) {
                if (obj.ObjectType == ObjectType.PlayerStart) {
                    PlayerStart = (obj.X + 17, obj.Y + 23);
                    hasPlayerStart = true;
                }
                if(obj.ObjectType == ObjectType.Warp)
                {
                    Warp = (obj.X + 16, obj.Y + 16);
                    hasWarp = true;
                }
                if (obj.ObjectType == ObjectType.Platform)
                {
                    platforms.Add(obj);
                }
            }
            objects.Sort(Comparer<Object>.Create((o1, o2) => o1.CollisionType.CompareTo(o2.CollisionType)));
            Objects = ImmutableArray.CreateRange(objects);
            Bmp = GenerateCollisionImage(false);
            if (objects.Any(o => o.ObjectType == ObjectType.Apple))
                AppleFrameB = GenerateCollisionImage(true);
            var warpOwners = new Dictionary<(int, int), Object?>();
            (var cmap, var vineDistance) = GenerateCollisionMap(warpOwners);
            CollisionMap = new(cmap, platforms, vineDistance, AppleFrameB == null ? null : AppleCells())
                { WarpOwners = warpOwners };
        }

        // An inverted player at the bottom edge probes four rows below the
        // room. Padding belongs to collision data only, never to player bounds.
        internal const int MaskHeight = HEIGHT + 4;

        private byte[] AppleCells()
        {
            var cells = new byte[WIDTH * MaskHeight];
            foreach (var apple in Objects)
            {
                if (apple.ObjectType != ObjectType.Apple) continue;
                for (int dy = 0; dy < appleMask.GetLength(1); dy++)
                for (int dx = 0; dx < appleMask.GetLength(0); dx++)
                {
                    int x = apple.X + dx - 5, y = apple.Y + dy - 8;
                    if ((uint)x >= WIDTH || (uint)y >= MaskHeight) continue;
                    if (appleMask[dx, dy]) cells[y * WIDTH + x] |= 1;
                    if (appleMaskB[dx, dy]) cells[y * WIDTH + x] |= 2;
                }
            }
            return cells;
        }

        private ImageSource GenerateCollisionImage(bool second)
        {
            DrawingGroup drawingGroup = new DrawingGroup();
            
            var mapBounds = new RectangleGeometry(new Rect(0, 0, WIDTH, HEIGHT));
            drawingGroup.Children.Add(new GeometryDrawing(Brushes.Transparent, new Pen(), mapBounds));

            // Vine contact lives in a separate distance field. Draw its sprites
            // first (None sorts first) so solids and hazards stay legible.
            foreach (Object o in Objects)
            {
                if (o.CollisionType == CollisionType.None &&
                    o.ObjectType is not (ObjectType.VineLeft or ObjectType.VineRight)) continue;
                BitmapSource img = o.ObjectType == ObjectType.Apple
                    ? (second ? appleB : appleA) : toImage[o.ObjectType];
                // Match the hitbox grid exactly. DPI-scaled sizes blend pixels at overlapping sprite edges.
                Rect rect = new Rect(o.X - 5, o.Y - 8, img.PixelWidth, img.PixelHeight);
                drawingGroup.Children.Add(new ImageDrawing(img, rect));
                
            }
            drawingGroup.ClipGeometry = mapBounds;
            DrawingImage drawingImage = new DrawingImage(drawingGroup);
            drawingImage.Freeze();

            return drawingImage;
        }

        private (CollisionType[,], VineDistance[,,]) GenerateCollisionMap(Dictionary<(int, int), Object?> warpOwners)
        {

            var query = (from o in Objects
                         where o.CollisionType != CollisionType.None && o.ObjectType != ObjectType.Apple
                         let hitbox = toHitbox[o.ObjectType]
                         from spriteX in Enumerable.Range(0, hitbox.GetLength(0))
                         from spriteY in Enumerable.Range(0, hitbox.GetLength(1))
                         where hitbox[spriteX, spriteY]
                         let x = o.X + spriteX - 5
                         let y = o.Y + spriteY - 8
                         where 0 <= x && x < WIDTH && 0 <= y && y < MaskHeight
                         group new { x, y, o } by (x, y) into pixel
                         select pixel);
            var collision = new CollisionType[WIDTH, MaskHeight];
            for (int i = 0; i < WIDTH; i++)
            {
                for (int j = 0; j < MaskHeight; j++)
                {
                    collision[i, j] = CollisionType.None;
                }
            }
            var comparer = Comparer<CollisionType>.Create((a, b) => b.CompareTo(a));
            foreach (var pixel in query)
            {
                collision[pixel.Key.x, pixel.Key.y] = (from o in pixel select o.o.CollisionType).Aggregate((a, b) => a | b);
                if ((collision[pixel.Key.x, pixel.Key.y] & CollisionType.Warp) != 0)
                {
                    foreach (var hit in pixel)
                        if (hit.o.ObjectType == ObjectType.Warp && !warpOwners.TryAdd(pixel.Key, hit.o))
                            warpOwners[pixel.Key] = null; // Overlapping entrances are ambiguous.
                }
            }

            //vine distance matrix
            var vineDistances = new VineDistance[WIDTH, MaskHeight, Enum.GetNames(typeof(VineArrayIdx)).Length];
            var query2 = from o in Objects
                         where o.ObjectType == ObjectType.VineLeft || o.ObjectType == ObjectType.VineRight
                         select o;
            foreach (Object vine in query2)
            {
                if (vine.ObjectType == ObjectType.VineRight)
                {
                    vineDistanceHelper(vineDistances, VineArrayIdx.VINERIGHTFACINGRIGHT, vine, 0, 0);
                    vineDistanceHelper(vineDistances, VineArrayIdx.VINERIGHTFACINGLEFT, vine, 0, 2);
                }
                else
                {
                    vineDistanceHelper(vineDistances, VineArrayIdx.VINELEFTFACINGRIGHT, vine, 18, 0);
                    vineDistanceHelper(vineDistances, VineArrayIdx.VINELEFTFACINGLEFT, vine, 18, 2);
                }
            }

            return (collision, vineDistances);

            static void vineDistanceArrayHelper(VineDistance[,,] vineDistances, VineArrayIdx idx, int x, int y, VineDistance distance)
            {
                if ((uint)x < WIDTH && (uint)y < MaskHeight)
                    vineDistances[x, y, (int)idx] = (VineDistance)Math.Max((byte)distance, (byte)vineDistances[x, y, (int)idx]);
            }

            static void vineDistanceHelper(VineDistance[,,] vineDistance, VineArrayIdx idx, Object vine, int offset, int bbox_extension)
            {
                vineDistanceArrayHelper(vineDistance, idx, vine.X - 6 + offset, vine.Y - 9, VineDistance.CORNER);
                vineDistanceArrayHelper(vineDistance, idx, vine.X - 6 + offset, vine.Y + 44, VineDistance.CORNER);
                vineDistanceArrayHelper(vineDistance, idx, vine.X + 19 + offset + bbox_extension, vine.Y - 9, VineDistance.CORNER);
                vineDistanceArrayHelper(vineDistance, idx, vine.X + 19 + offset + bbox_extension, vine.Y + 44, VineDistance.CORNER);
                foreach (int x in Enumerable.Range(-5 + offset, 24 + bbox_extension))
                {
                    vineDistanceArrayHelper(vineDistance, idx, vine.X + x, vine.Y - 9, VineDistance.EDGE);
                    vineDistanceArrayHelper(vineDistance, idx, vine.X + x, vine.Y + 44, VineDistance.EDGE);
                }
                foreach (int y in Enumerable.Range(-8, 52))
                {
                    vineDistanceArrayHelper(vineDistance, idx, vine.X - 6 + offset, vine.Y + y, VineDistance.EDGE);
                    vineDistanceArrayHelper(vineDistance, idx, vine.X + 19 + offset + bbox_extension, vine.Y + y, VineDistance.EDGE);
                }
                var query3 = from x in Enumerable.Range(-5 + offset, 24 + bbox_extension)
                             from y in Enumerable.Range(-8, 52)
                             select (x, y);
                foreach ((int x, int y) in query3)
                {
                    vineDistanceArrayHelper(vineDistance, idx, vine.X + x, vine.Y + y, VineDistance.INSIDE);
                }
            }
        }



        public override string ToString()
        {
            StringBuilder sb = new("");

            sb.Append($"\nObjects ({Objects.Length}):");

            foreach (Object o in Objects)
            {
                sb.AppendLine(o.ToString());
            }

            return sb.ToString();
        }

        private static readonly Dictionary<ObjectType, BitmapSource> toImage;
        private static readonly Dictionary<ObjectType, bool[,]> toHitbox;
        private static readonly BitmapSource appleA = AppleClock.Mask(false), appleB = AppleClock.Mask(true);
        private static readonly bool[,] appleMask = GetHitbox(appleA), appleMaskB = GetHitbox(appleB);
        static Map()
        {
            toImage = new Dictionary<ObjectType, BitmapSource>();
            toHitbox = new Dictionary<ObjectType, bool[,]>();
            foreach (string e in Enum.GetNames(typeof(ObjectType)))
            {
                ObjectType o = (ObjectType)Enum.Parse(typeof(ObjectType), e);
                if (o == ObjectType.Apple) continue;
                BitmapSource img = GetImage(e.ToLowerInvariant());
                // Cache immutable sprites so a later map can use them on a different dispatcher.
                img.Freeze();

                toImage.Add(o, img);
                toHitbox.Add(o, GetHitbox(img));
            }
        }

        private static bool[,] GetHitbox(BitmapSource img)
        {
            var hitbox = new bool[img.PixelWidth, img.PixelHeight];

            int[] argbValues = new int[img.PixelHeight * img.PixelWidth];
            var stride = img.PixelWidth * img.Format.BitsPerPixel / 8;
            img.CopyPixels(argbValues, stride, 0);

            var query = from x in Enumerable.Range(0, img.PixelWidth)
                        from y in Enumerable.Range(0, img.PixelHeight)
                        where (argbValues[y * img.PixelWidth + x] & 0xff000000) != 0
                        select (x, y);
            foreach ((int x, int y) in query)
            {
                hitbox[x, y] = true;
            }

            return hitbox;
        }

        private static BitmapSource GetImage(string fileName)
        {
            try
            {

                Uri path = new Uri(@$"pack://application:,,,/Jump Bruteforcer;component/images/{fileName}.png", UriKind.Absolute);
                return new BitmapImage(path);
            }
            catch (IOException)
            {

                return BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgra32, null, new byte[] { 0, 0, 0, 0 }, 4);
            }

        }
    }
}
