using System.Collections.Generic;
using UnityEngine;
using static RatLab.Rooms.RoomPlan;

namespace RatLab.Rooms;

internal sealed partial class RoomsGeometry
{
    private const int Ink = 0x342e35, Wood = 0x945636, Oak = 0xd99454, Cream = 0xffedc5, Plaster = 0xefdbba;
    private const int Brass = 0xf2b74c, Sea = 0x39dee1, Red = 0xcd4332, Leaf = 0x3f865a, Steel = 0x9bafb0;
    private static readonly (string Name, int Wall, int Trim, int Tile, int Alternate)[] Themes =
    {
        ("Diner",   0xffd9ad, 0xa6343b, 0xf2dfbc, 0xc9755d),
        ("Espresso",0xc8e4cb, 0x1c7168, 0xac7860, 0xd29b70),
        ("Fish",    0xc1dbe1, 0x255379, 0xd6e4df, 0x89adbd),
        ("Bakery",  0xffc184, 0xa44724, 0xd6a069, 0xc2854d),
        ("Garden",  0xe3e7a7, 0x456a39, 0xc1be87, 0xe8dbab),
        ("Pantry",  0xf4ce77, 0x714131, 0xb78862, 0xe3b87d),
        ("Scullery",0xbaded9, 0x346377, 0xb5ccd0, 0x83acaa),
        ("Cellar",  0xe7b7aa, 0x6c314e, 0xae6b59, 0x92504d)
    };
    private readonly int[] _panels = new int[Themes.Length];
    private readonly bool[] _moon = new bool[Themes.Length];

    private void Tiles(int room)
    {
        var t = Themes[room];
        const int n = 6;
        const float step = Step / n;
        for (int row = 0; row < n; row++)
            for (int col = 0; col < n; col++)
            {
                var center = At((col + .5f) * step - Half, 0, (row + .5f) * step - Half);
                int tile = (row + col) % 2 == 0 ? t.Tile : t.Alternate;
                Plane(tile, center, _front * (step - .008f), _right * (step - .008f));
                if (room is 0 or 2 or 4 or 7 && col > 0 && row > 0)
                {
                    var corner = center - (_right + _front) * (step * .5f);
                    Plane(t.Trim, corner + Vector3.up * .001f, (_front + _right) * .058f, (_right - _front) * .058f);
                }
            }
    }

    private void Pendant(int room)
    {
        var t = Themes[room];
        bool cool = room is 2 or 6;
        if (cool || room == 5)
        {
            for (int side = -1; side <= 1; side += 2)
                Box(Ink, side * .38f, 2.81f, 0, .025f, .18f, .025f);
            Box(t.Trim, 0, 2.71f, 0, 1.08f, .10f, .35f);
            Box(Glow, 0, 2.636f, 0, 1f, .05f, .28f);
            for (int i = -2; i <= 2; i++)
                Box(Steel, i * .24f, 2.602f, 0, .016f, .02f, .31f);
        }
        else
        {
            Round(Ink, 0, 2.75f, 0, .15f, .035f, .035f);
            Round(Brass, 0, 2.72f, 0, .06f, .094f, .068f);
            Round(t.Trim, 0, 2.63f, 0, .12f, .322f, .097f);
            Round(Brass, 0, 2.60f, 0, .031f, .327f, .327f);
            Round(Glow, 0, 2.565f, 0, .035f, .212f, .296f);
        }
        LightAt(At(0, 2.31f, 0), cool ? new Color32(224, 248, 255, 255) : new Color32(255, 232, 201, 255));
    }

    // 面板用单面图元。门框、门楣与踢脚线均留在开口之外，低矮视角也能识别鼠洞。
    private void Panel(int room, int target, float width, float height)
    {
        var t = Themes[room];
        float half = width * .5f;
        bool door = height == DoorHeight;
        if (width == 0)
            Bay(0, Span);
        else
        {
            float side = (Span - width) * .5f;
            for (int s = -1; s <= 1; s += 2)
                Bay(s * (side + width) * .5f, side);
            Strip(t.Wall, 0, (height + WallHeight) * .5f, width, WallHeight - height, .002f);
            if (!door)
            {
                Strip(t.Trim, 0, (height + .79f) * .5f, width, .79f - height, .004f);
                Strip(Brass, 0, .79f, width, .038f, .006f);
            }
        }
        Strip(t.Trim, 0, 2.847f, Span, .105f, .007f);
        Strip(Brass, 0, 2.785f, Span, .019f, .008f);

        if (width > 0)
        {
            int band = door ? Brass : Sea;
            for (int s = -1; s <= 1; s += 2)
            {
                Strip(Ink, s * (half + .065f), height * .5f, .13f, height, .011f);
                Strip(band, s * (half + .03f), height * .5f, .046f, height, .013f);
                // 两道向内收的地砖镶线在鼠视角提示通路，墙外没有假门槛。
                Plane(band, At(s * (half - .04f), .002f, .22f), _front * .37f, _right * .043f);
            }
            Strip(Ink, 0, height + .056f, width + .26f, .112f, .011f);
            Strip(band, 0, height + .031f, width + .105f, .044f, .013f);
            Badge(target, 0, door ? 2.716f : .643f, .25f);
        }

        if (!door)
        {
            int index = _panels[room]++;
            if (index == 0)
            {
                Strip(t.Trim, 0, 1.75f, 1.57f, .91f, .005f);
                Strip(Ink, 0, 1.75f, 1.48f, .83f, .007f);
                for (int i = -1; i <= 1; i++)
                    Strip(Brass, 0, 1.75f + .09f * i, 1.33f - .14f * Mathf.Abs(i), .021f, .009f);
                Disc(Brass, 0, 1.75f, .011f, .367f);
                Disc(t.Trim, 0, 1.75f, .013f, .321f);
                Letter(room, 0, 1.75f, .071f, .017f);
            }
            else if (target < 0 && index % 3 != 2)
                Window(room, index);
            else if (index % 3 == 1 || (index % 3 == 0 && room is 3 or 5 or 6))
                Utensils(t.Trim);
            else
                Print(room, index);
        }

        void Bay(float x, float span)
        {
            Strip(t.Wall, x, 1.845f, span, 2.11f, .002f);
            Strip(t.Trim, x, .395f, span, .79f, .004f);
            Strip(Ink, x, .066f, span, .132f, .006f);
            Strip(Brass, x, .79f, span, .038f, .006f);
            int panels = Mathf.RoundToInt(span / .48f);
            float pitch = span / panels;
            for (int col = 0; col < panels; col++)
                Strip(Ink, x - span * .5f + (col + .5f) * pitch, .433f, .024f, .564f, .006f);
        }
    }

    private void Strip(int color, float x, float y, float width, float height, float offset) =>
        Plane(color, At(x, y, FaceZ + offset), _right * width, Vector3.up * height);

    // 窗外的剪影同样由网格组成，外墙仍是实心墙，镜头不会透出到原餐厅。
    private void Window(int room, int index)
    {
        int trim = Themes[room].Trim;
        Strip(Ink, 0, 1.79f, 2.35f, 1.45f, .005f);
        Strip(0x465474, 0, 1.79f, 2.24f, 1.34f, .007f);
        Strip(0xb77474, 0, 1.41f, 2.24f, .58f, .009f);
        if (!_moon[room])
        {
            Disc(Glow, index % 2 == 0 ? .29f : -.83f, 2.028f, .011f, .147f);
            _moon[room] = true;
        }
        else
        {
            for (int i = -3; i <= 3; i++)
                Strip(Cream, i * .298f + .074f, 1.952f + .105f * (i % 2), .022f, .035f, .011f);
        }
        for (int i = -5; i <= 5; i++)
        {
            float x = i * .203f;
            int floors = 1 + (i * i + room * i + room + 25 + index) % 4;
            float h = .21f + floors * .136f;
            Strip(i % 2 == 0 ? Ink : 0x323d57, x, 1.12f + h * .5f, .203f, h, .013f);
            for (int j = 0; j < floors; j++)
                Strip((i + j) % 2 == 0 ? Brass : 0x8296ae, x - .039f, 1.264f + j * .134f, .043f, .057f, .015f);
        }
        for (int i = -1; i <= 1; i++)
            Strip(Ink, i * .557f, 1.79f, .044f, 1.35f, .017f);
        Strip(Ink, 0, 1.605f, 2.24f, .041f, .018f);
        Strip(trim, 0, 1.066f, 2.43f, .104f, .021f);
        for (int i = -6; i <= 6; i++)
        {
            int color = i % 2 == 0 ? trim : Cream;
            Strip(color, i * .187f, 2.406f, .187f, .229f, .022f);
            Disc(color, i * .187f, 2.29f, .024f, .0935f);
        }
    }

    private void Utensils(int trim)
    {
        Strip(Ink, 0, 2.16f, 1.55f, .068f, .007f);
        Strip(Brass, 0, 2.179f, 1.51f, .024f, .009f);
        for (int i = -2; i <= 2; i++)
        {
            float x = i * .313f;
            bool pan = i % 2 == 0;
            Disc(Brass, x, 2.147f, .011f, .044f);
            Strip(Ink, x, 1.962f, .042f, .364f, .013f);
            Disc(Ink, x, 1.62f, .015f, pan ? .184f : .094f);
            Disc(pan ? trim : Steel, x, 1.62f, .018f, pan ? .147f : .07f);
            if (!pan)
                Strip(Steel, x, 1.82f, .028f, .311f, .019f);
        }
    }

    // 水果、咖啡、鱼和煎蛋的平面招贴，和房号共用色板。
    private void Print(int room, int index)
    {
        int trim = Themes[room].Trim;
        Strip(Ink, 0, 1.74f, 1.075f, 1.267f, .005f);
        Strip(Cream, 0, 1.74f, 1.008f, 1.202f, .007f);
        Strip(trim, 0, 1.74f, .922f, 1.114f, .009f);
        for (int s = -1; s <= 1; s += 2)
            Strip(Brass, 0, 1.74f + s * .448f, .706f, .019f, .011f);
        if (room is 0 or 3)
        {
            Disc(Cream, .069f, 1.83f, .012f, .213f);
            Disc(Cream, -.122f, 1.677f, .013f, .216f);
            Disc(Brass, -.018f, 1.744f, .014f, .134f);
            Disc(Glow, .027f, 1.807f, .016f, .03f);
        }
        else if (room is 1 or 6)
        {
            Disc(Cream, -.18f, 1.65f, .013f, .137f);
            Disc(trim, -.18f, 1.65f, .015f, .085f);
            Strip(Cream, .053f, 1.636f, .362f, .283f, .017f);
            Strip(Cream, 0, 1.435f, .58f, .046f, .017f);
            for (int i = -1; i <= 1; i++)
                Strip(Brass, .054f + i * .096f, 1.925f, .029f, .217f - Mathf.Abs(i) * .085f, .019f);
        }
        else if (room == 2)
        {
            Plane(Red, At(.214f, 1.744f, FaceZ + .013f), (_right + Vector3.up) * .142f,
                (Vector3.up - _right) * .142f);
            Disc(Brass, -.073f, 1.744f, .015f, .202f);
            Disc(Ink, -.162f, 1.783f, .017f, .034f);
            Disc(Sea, -.274f, 1.976f, .017f, .051f);
        }
        else
        {
            Disc(room == 7 ? 0x9b6181 : Red, -.082f, 1.724f, .013f, .207f);
            Disc(index % 2 == 0 ? Brass : 0xee7842, .089f, 1.652f, .015f, .187f);
            Plane(0x9cb859, At(.11f, 1.983f, FaceZ + .017f), (_right + Vector3.up) * .145f,
                (Vector3.up - _right) * .086f);
        }
    }

    private void Badge(int room, float x, float y, float size)
    {
        Strip(Brass, x, y, size * 1.43f, size, .015f);
        Strip(Themes[room].Trim, x, y, size * 1.28f, size * .88f, .017f);
        Letter(room, x, y, size * .137f, .019f);
    }

    // 房号与 .room 文件一致。在墙的正面看，阅读方向是局部 -X。
    private static readonly int[,] Glyphs =
    {
        { 14, 17, 31, 17, 17 }, { 30, 17, 30, 17, 30 }, { 15, 16, 16, 16, 15 }, { 30, 17, 17, 17, 30 },
        { 31, 16, 30, 16, 31 }, { 31, 16, 30, 16, 16 }, { 15, 16, 23, 17, 15 }, { 17, 17, 31, 17, 17 }
    };

    private void Letter(int room, float x, float y, float unit, float offset)
    {
        for (int i = 0; i < 5; i++)
            for (int j = 0; j < 5; j++)
                if ((Glyphs[room, i] & (1 << j)) != 0)
                    Strip(Cream, x + (j - 2) * unit, y + (2 - i) * unit, unit, unit, offset);
    }

    private void Disc(int color, float x, float y, float offset, float radius)
    {
        var center = At(x, y, FaceZ + offset);
        for (int i = 0; i < 16; i += 2)
            Face(color, center, Point(i), Point(i + 1), Point(i + 2));

        Vector3 Point(int i) => center + (_right * Mathf.Cos(i * Mathf.PI / 8f) +
            Vector3.up * Mathf.Sin(i * Mathf.PI / 8f)) * radius;
    }

    // 八边形的锥台。内外沿分面，保留金属杯、瓷盘、灯罩在侧光下的棱线。
    private void Round(int color, float x, float bottom, float z, float height, float low, float high)
    {
        var a = At(x, bottom, z);
        var b = a + Vector3.up * height;
        for (int i = 0; i < 8; i++)
        {
            var d = Direction(i);
            var e = Direction(i + 1);
            Face(color, a + d * low, b + d * high, b + e * high, a + e * low);
            if (i % 2 == 0)
            {
                var f = Direction(i + 2);
                Face(color, a, a + d * low, a + e * low, a + f * low);
                Face(color, b, b + f * high, b + e * high, b + d * high);
            }
        }

        Vector3 Direction(int i) => _right * Mathf.Cos(i * Mathf.PI / 4f) + _front * Mathf.Sin(i * Mathf.PI / 4f);
    }

    // 每格四角各放得下 .72 宽的物件。相邻的两格可以共用一组餐桌，仍留出十字中线。
    private void Furnish(RoomPlan plan, int room)
    {
        const float offset = 1.32f;
        var free = new List<int>(3);
        for (int i = 0; i < Count; i++)
            if (plan.Rooms[i] == room && i != RoomPlan.Nest && i != Cage && i != plan.Bell && i != plan.Valve)
                free.Add(i);
        var dining = Vector3.zero;
        int a = -1, b = -1;
        foreach (var edge in plan.Edges)
        {
            if (edge.Kind != RoomKind.Open || !free.Contains(edge.A) || !free.Contains(edge.B))
                continue;
            a = edge.A;
            b = edge.B;
            dining = edge.AlongX ? Vector3.forward : Vector3.right;
            if (OpenBehind(a, dining) || OpenBehind(b, dining))
                dining = -dining;
            Frame((Cell(a) + Cell(b)) * .5f - dining * offset, dining);
            Table(room);
            break;
        }
        for (int i = 0; i < free.Count; i++)
        {
            int cell = free[i];
            var front = -dining;
            if (cell != a && cell != b)
            {
                front = Vector3.forward;
                if (OpenBehind(cell, front))
                    front = Vector3.right;
                if (OpenBehind(cell, front))
                    front = Vector3.back;
            }
            var corner = Vector3.Cross(Vector3.up, front) * (cell % 2 == 0 ? offset : -offset);
            var back = Cell(cell) - front * offset;
            Frame(back + corner, front);
            if (i == 1)
                Planter();
            else
                Station(room, i > 0);
            if (i == 0)
            {
                Frame(back - corner, front);
                if (room is 0 or 7)
                    Booth(room);
                else
                    Crate(room);
            }
        }

        bool OpenBehind(int cell, Vector3 front)
        {
            int other = cell + (int)front.z * Width - (int)front.x;
            return other >= 0 && other < Count && (front.x == 0 || cell / Width == other / Width)
                && plan.Rooms[other] == room;
        }
    }

    private void Table(int room)
    {
        var set = Child("Dining set");
        int fabric = Themes[room].Trim;
        // 压在桌椅下的织毯不另加碰撞，鼠从桌底经过时不会遇到隐形台阶。
        Plane(Ink, At(0, .002f, 0), _front * .686f, _right * 1.582f);
        Plane(fabric, At(0, .003f, 0), _front * .632f, _right * 1.532f);
        Round(Ink, 0, .004f, 0, .045f, .165f, .113f);
        Block(set, Wood, 0, .38f, 0, .105f, .76f, .105f);
        Block(set, Oak, 0, .799f, 0, .65f, .08f, .61f);
        Box(fabric, 0, .844f, 0, .21f, .012f, .615f);
        for (int s = -1; s <= 1; s += 2)
        {
            // 空座和桌下可穿行。座背、坐垫和腿分别参与原版角色、抓取与视线检测。
            Round(Ink, s * .526f, .004f, 0, .039f, .132f, .086f);
            Block(set, Wood, s * .526f, .18f, 0, .08f, .36f, .08f);
            Block(set, fabric, s * .526f, .411f, 0, .36f, .104f, .44f);
            Block(set, Wood, s * .7f, .66f, 0, .064f, .55f, .42f);
            Box(fabric, s * .665f, .734f, 0, .049f, .3f, .377f);
            Round(Cream, s * .196f, .839f, 0, .02f, .089f, .108f);
            Round(Cream, s * .14f, .84f, s * .183f, .108f, .039f, .05f);
            Round(Ink, s * .14f, .948f, s * .183f, .004f, .039f, .039f);
        }
        Round(Brass, 0, .85f, 0, .12f, .06f, .029f);
        Round(Glow, 0, .97f, 0, .08f, .03f, .008f);
    }

    private void Booth(int room)
    {
        var bench = Child("Banquette");
        int fabric = Themes[room].Trim;
        Block(bench, Wood, 0, .18f, 0, .68f, .36f, .62f);
        Block(bench, fabric, 0, .43f, .015f, .7f, .14f, .65f);
        Block(bench, fabric, 0, .81f, -.25f, .7f, .67f, .164f);
        Box(Brass, 0, 1.151f, -.25f, .71f, .026f, .169f);
        for (int i = -1; i <= 1; i++)
        {
            Box(Red, i * .215f, .805f, -.154f, .198f, .544f, .055f);
            Box(Brass, i * .215f, .861f, -.122f, .028f, .028f, .021f);
        }
    }

    private void Crate(int room)
    {
        var crate = Child("Market crate");
        Block(crate, Wood, 0, .19f, 0, .63f, .38f, .6f);
        for (int row = 0; row < 3; row++)
            Box(Oak, 0, .065f + .13f * row, 0, .65f, .09f, .63f);
        for (int i = -1; i <= 1; i++)
            for (int j = -1; j <= 1; j++)
            {
                int color = (i + j + room) % 2 == 0 ? Red : Brass;
                Round(color, i * .19f, .37f, j * .175f, .104f, .083f, .059f);
                Box(Leaf, i * .19f, .481f, j * .175f, .07f, .017f, .025f);
            }
        Collider(crate, 0, .422f, 0, .55f, .094f, .52f);
    }

    private void Planter()
    {
        var pot = Child("Bay tree");
        Round(Wood, 0, 0, 0, .398f, .18f, .258f);
        Round(Oak, 0, .374f, 0, .084f, .284f, .284f);
        Round(Ink, 0, .458f, 0, .012f, .239f, .239f);
        Collider(pot, 0, .23f, 0, .453f, .46f, .453f);
        Block(pot, Wood, 0, .714f, 0, .08f, .53f, .08f);
        Round(0x295340, 0, .87f, 0, .24f, .14f, .349f);
        Round(Leaf, 0, 1.11f, 0, .26f, .35f, .202f);
        Round(0x80ac61, 0, 1.37f, 0, .104f, .202f, .057f);
        Collider(pot, 0, 1.155f, 0, .495f, .53f, .495f);
        for (int i = -1; i <= 1; i++)
            Round(Brass, i * .176f, 1.049f + (i == 0 ? .143f : 0), i == 0 ? .29f : .25f, .093f, .065f, .04f);
    }

    private void Station(int room, bool alternate)
    {
        if (room == 0)
        {
            Booth(room);
            return;
        }
        if (room == 4)
        {
            if (alternate)
                Crate(room);
            else
                Planter();
            return;
        }
        var counter = Child(Themes[room].Name);
        int finish = Themes[room].Trim;
        Block(counter, finish, 0, .454f, 0, .66f, .908f, .614f);
        Block(counter, room is 2 or 6 ? Steel : Oak, 0, .954f, 0, .707f, .092f, .678f);
        Box(Ink, 0, .066f, 0, .67f, .132f, .625f);
        if (room == 3)
        {
            // 烤箱、双灶和一只有盖的汤锅。
            Box(Ink, 0, .452f, .32f, .559f, .487f, .03f);
            Box(0x8b3927, 0, .42f, .34f, .47f, .272f, .016f);
            Box(Glow, 0, .342f, .352f, .34f, .028f, .01f);
            Box(Steel, 0, .659f, .344f, .436f, .036f, .032f);
            for (int i = -1; i <= 1; i++)
                Box(Brass, i * .18f, .813f, .317f, .058f, .058f, .045f);
            for (int s = -1; s <= 1; s += 2)
                Round(Ink, s * .159f, 1, 0, .024f, .125f, .125f);
            float x = alternate ? -.159f : .159f;
            Round(Red, x, 1.024f, 0, .173f, .117f, .134f);
            Round(Steel, x, 1.197f, 0, .048f, .14f, .055f);
            Round(Ink, x, 1.245f, 0, .041f, .028f, .028f);
            Collider(counter, x, 1.121f, 0, .24f, .242f, .24f);
            return;
        }

        for (int i = -1; i <= 1; i += 2)
        {
            Box(Plaster, i * .15f, .467f, .314f, .28f, .586f, .026f);
            Box(Brass, i * .056f, .637f, .344f, .034f, .135f, .032f);
        }
        if (room == 1)
            Espresso(counter);
        else if (room == 2)
            Aquarium(counter);
        else if (room == 6)
            Wash(counter);
        else
            Shelves(counter, room == 7);
    }

    private void Espresso(GameObject counter)
    {
        Block(counter, Red, 0, 1.22f, -.155f, .555f, .44f, .255f);
        Block(counter, Red, 0, 1.398f, .058f, .563f, .211f, .21f);
        Box(Ink, 0, 1.407f, .168f, .492f, .092f, .025f);
        Box(Steel, 0, 1.024f, .109f, .53f, .047f, .27f);
        for (int s = -1; s <= 1; s += 2)
        {
            Box(Brass, s * .122f, 1.268f, .096f, .062f, .079f, .07f);
            Box(Glow, s * .122f, 1.42f, .184f, .038f, .027f, .015f);
            Round(Cream, s * .122f, 1.049f, .106f, .121f, .053f, .074f);
            Round(Wood, s * .122f, 1.17f, .106f, .004f, .061f, .061f);
        }
    }

    private void Aquarium(GameObject counter)
    {
        Block(counter, Ink, 0, 1.318f, -.039f, .68f, .635f, .48f);
        Box(0x217c90, 0, 1.317f, .209f, .606f, .504f, .024f);
        Box(Glow, 0, 1.569f, .231f, .582f, .014f, .015f);
        for (int i = -1; i <= 1; i++)
        {
            float x = i * .147f, y = i == 0 ? 1.437f : 1.226f;
            Disc(Brass, x, y, .139f, .068f);
            Plane(Red, At(x + .078f, y, .232f), (_right + Vector3.up) * .046f,
                (Vector3.up - _right) * .046f);
            Disc(Ink, x - .032f, y + .015f, .144f, .011f);
            Disc(Sea, x - .065f, y + .079f, .14f, .014f);
        }
    }

    private void Wash(GameObject counter)
    {
        Box(Ink, -.114f, 1.008f, .012f, .354f, .017f, .321f);
        Box(0x8ad1d2, -.114f, 1.019f, .012f, .294f, .01f, .273f);
        Block(counter, Steel, -.114f, 1.149f, -.22f, .043f, .298f, .043f);
        Block(counter, Steel, -.114f, 1.282f, -.134f, .043f, .04f, .205f);
        Box(Steel, -.114f, 1.24f, -.048f, .042f, .059f, .043f);
        for (int i = 0; i < 6; i++)
            Round(Cream, .194f, 1 + i * .039f, .067f, .039f, .091f, .128f);
        Collider(counter, .194f, 1.117f, .067f, .209f, .234f, .209f);
    }

    private void Shelves(GameObject counter, bool wine)
    {
        Block(counter, Wood, 0, 1.453f, -.22f, .642f, .906f, .07f);
        for (int i = 0; i < 2; i++)
        {
            float y = 1f + i * .44f;
            Block(counter, Oak, 0, y + .415f, -.016f, .678f, .05f, .49f);
            for (int j = -1; j <= 1; j++)
            {
                int color = wine ? (j == 0 ? 0x67283d : 0x234b3d) : (i + j) % 2 == 0 ? Red : Leaf;
                float x = j * .2f, r = wine ? .062f : .081f, h = wine ? .205f : .166f;
                Round(color, x, y, 0, h, r, r);
                Round(Cream, x, y + .05f, 0, .081f, r + .003f, r + .003f);
                if (wine)
                {
                    Round(color, x, y + h, 0, .055f, r, .025f);
                    Round(color, x, y + h + .055f, 0, .089f, .024f, .024f);
                }
                Round(Brass, x, y + (wine ? .349f : h), 0, .029f, wine ? .027f : r, wine ? .027f : r);
            }
            Collider(counter, 0, y + (wine ? .18f : .094f), 0, .54f, wine ? .36f : .188f, .145f);
        }
    }
}
