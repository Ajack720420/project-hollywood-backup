#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using ProjectHollywood.Editor.Expansion;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using UnityEditor;
using UnityEngine;
using L = ProjectHollywood.Gameplay.AfterPartyLayout;

namespace ProjectHollywood.Editor.AfterParty
{
    // Everything outdoors north of the Ave and behind the houses, laid out for chases: Bad Boy Salvage's container maze
    // with loops through it and dead ends to get caught in, the party lot (open, lit, loud: where Diddy can see you), the
    // courts behind the east houses and the community garden behind the west ones, plus the street furniture.
    public static partial class AfterPartyBuilder
    {
        // ---------------------------------------------------------------- shared pieces

        /// <summary>A chain-link fence run with real gaps (from, to along a straight line; gaps as distances from `from`).</summary>
        static void ChainFence(Transform parent, string name, Vector3 from, Vector3 to, params (float a, float b)[] gaps)
        {
            var run = Group(parent, name);
            var dir = (to - from).normalized; float length = (to - from).magnitude;
            var rot = Quaternion.LookRotation(Vector3.Cross(dir, Vector3.up));
            bool InGap(float d) => gaps.Any(g => d > g.a - .05f && d < g.b + .05f);
            float segStart = -1f;
            for (float d = 0; d <= length + .01f; d += .25f)
            {
                bool gap = InGap(d) || d >= length;
                if (!gap && segStart < 0) segStart = d;
                if ((gap || d + .25f > length + .01f) && segStart >= 0)
                {
                    float end = Mathf.Min(d, length);
                    if (end - segStart > .3f)
                    {
                        var col = Group(run, "Fence collision"); col.position = from + dir * ((segStart + end) * .5f) + Vector3.up * 1f; col.rotation = rot;
                        col.gameObject.AddComponent<BoxCollider>().size = new Vector3(end - segStart, 2f, .12f);
                        for (float b = segStart; b + 2.9f <= end + .05f; b += 3f)
                            kit.Spawn("DHB_Fence_Chain_Bay_H183", run, from + dir * (b + 1.5f), rot, null, null, "Chain link bay", false);
                        float rest = (end - segStart) % 3f;
                        if (rest > .4f) kit.Spawn("DHB_Fence_Chain_Bay_H183", run, from + dir * (end - rest * .5f), rot, new Vector3(rest / 3f, 1, 1), null, "Chain link bay", false);
                        for (float b = segStart; b <= end + .05f; b += 3f) Block(run, "Fence post", from + dir * b + Vector3.up * .95f, new Vector3(.07f, 1.9f, .07f), steel, false, 1f);
                    }
                    segStart = -1f;
                }
            }
        }

        // Painted corrugated steel: weathered paint over the rust texture, ribs from a generated normal map.
        static Material ContainerMat(int i)
        {
            var tints = new[] { new Color(.85f, .3f, .2f), new Color(.3f, .5f, .85f), new Color(.35f, .7f, .4f), new Color(.95f, .75f, .3f), new Color(.7f, .7f, .72f) };
            return Mat("ContainerPaint" + (i % tints.Length), tints[i % tints.Length], .28f, .25f, rust.GetTexture("_BaseMap"), CorrugationNormal());
        }

        static Texture2D corrugationNormal;
        static Texture2D CorrugationNormal()
        {
            if (corrugationNormal) return corrugationNormal;
            string path = AfterPartyAssets.Generated + "/AP_CorrugationNormal.png";
            if (!System.IO.File.Exists(path))
            {
                const int W = 128, H = 16; var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
                for (int x = 0; x < W; x++)
                {
                    // Four ribs per tile: the slope of the wave across the panel.
                    float slope = Mathf.Cos(x / (float)W * Mathf.PI * 8f) * .75f;
                    var n = new Vector3(-slope, 0, 1).normalized;
                    for (int y = 0; y < H; y++) tex.SetPixel(x, y, new Color(n.x * .5f + .5f, n.y * .5f + .5f, n.z * .5f + .5f));
                }
                System.IO.File.WriteAllBytes(path, tex.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(path);
                var ti = (TextureImporter)AssetImporter.GetAtPath(path); ti.textureType = TextureImporterType.NormalMap; ti.wrapMode = TextureWrapMode.Repeat; ti.SaveAndReimport();
            }
            return corrugationNormal = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /// <summary>A 20 ft shipping container (6.06 x 2.59 x 2.44), solid, on the ground or stacked; local +z is its door end.</summary>
        static Transform Container(Transform parent, Vector3 at, float yaw, int paint, float y = 0f)
        {
            var c = Group(parent, "Shipping container"); c.SetPositionAndRotation(at + Vector3.up * y, Quaternion.Euler(0, yaw, 0));
            var body = ContainerMat(paint); var frameMat = Mat("ContainerFrame", new Color(.08f, .08f, .085f), .35f, .5f);
            const float W = 2.44f, H = 2.59f, D = 6.06f;
            var shell = Block(c, "Container shell", new Vector3(0, H * .5f, 0), new Vector3(W - .06f, H - .08f, D - .06f), body, true, 1.2f);
            foreach (int sx in new[] { -1, 1 }) foreach (int sz in new[] { -1, 1 })
                Block(c, "Corner post", new Vector3(sx * (W * .5f - .07f), H * .5f, sz * (D * .5f - .07f)), new Vector3(.15f, H, .15f), frameMat, false, 1f);
            foreach (int sz in new[] { -1, 1 }) foreach (float yy in new[] { .07f, H - .07f })
                Block(c, "End rail", new Vector3(0, yy, sz * (D * .5f - .07f)), new Vector3(W, .14f, .15f), frameMat, false, 1f);
            foreach (float yy in new[] { .07f, H - .07f }) foreach (int sx in new[] { -1, 1 })
                Block(c, "Side rail", new Vector3(sx * (W * .5f - .05f), yy, 0), new Vector3(.1f, .14f, D), frameMat, false, 1f);
            // Door end: two leaves with locking bars.
            foreach (int s in new[] { -1, 1 })
            {
                Block(c, "Door leaf", new Vector3(s * W * .25f, H * .5f, D * .5f - .015f), new Vector3(W * .5f - .04f, H - .2f, .03f), body, false, 1f);
                foreach (float bx in new[] { .18f, .42f }) Block(c, "Locking bar", new Vector3(s * W * bx, H * .5f, D * .5f + .015f), new Vector3(.035f, H - .3f, .035f), frameMat, false, 1f);
            }
            return c;
        }

        static void Porch(Transform parent, Vector3 at, float yaw, string name, Color color)
        {
            var l = PointLight(parent, name, at, color, 1.1f, 6f);
            l.transform.rotation = Quaternion.Euler(0, yaw, 0);
        }

        /// <summary>A street lamp: the Flint pole with a downward spot named like Detroit's (the night director gives it a
        /// halo and a light shaft).</summary>
        static void StreetLamp(Transform parent, Vector3 at, float yaw)
        {
            var pole = Flintprop("streetlight", parent, at, yaw, 1f, false);
            var col = pole.AddComponent<CapsuleCollider>(); col.radius = .14f; col.height = 5f; col.center = new Vector3(0, 2.5f, 0);
            var head = pole.transform.TransformPoint(new Vector3(-1.45f, 4.85f, 0));
            var light = ExpansionKit.Light(night, "Light source", Vector3.zero, new Color(1, .70f, .43f), 12f, 17f, LightType.Spot, true, 116f, new Vector3(90, 0, 0));
            light.transform.position = head; light.innerSpotAngle = 65f; light.shadowNormalBias = .18f; light.shadowBias = .035f;
            DetroitHorrorPolishBuilder.ShadowTier(light, 1);
        }

        // ---------------------------------------------------------------- Bad Boy Salvage

        static void Salvage()
        {
            var y = L.SalvageYard;
            var root = salvageRoot;
            Block(root, "Salvage yard gravel", new Vector3((y.minX + y.maxX) * .5f, .005f, (y.minZ + y.maxZ) * .5f), new Vector3(y.maxX - y.minX, .02f, y.maxZ - y.minZ), gravel, false, 3f, 0, false);
            // Fence with a truck gate on the Ave, two gaps to the party lot, one to the woods.
            ChainFence(root, "Front fence", new Vector3(y.minX, 0, y.minZ), new Vector3(y.maxX, 0, y.minZ), (21f, 28f));
            ChainFence(root, "Party-lot fence", new Vector3(y.maxX, 0, y.minZ), new Vector3(y.maxX, 0, y.maxZ), (14f, 17.5f), (38f, 41.5f));
            ChainFence(root, "Back fence", new Vector3(y.maxX, 0, y.maxZ), new Vector3(y.minX, 0, y.maxZ), (30f, 33.5f));
            ChainFence(root, "Woods fence", new Vector3(y.minX, 0, y.maxZ), new Vector3(y.minX, 0, y.minZ), (16f, 19.5f), (34f, 37.5f));
            var gateSign = Group(root, "BAD BOY SALVAGE sign"); gateSign.SetPositionAndRotation(new Vector3(y.minX + 24.5f, 3.4f, y.minZ - .1f), Quaternion.identity);
            Block(gateSign, "Sign board", Vector3.zero, new Vector3(6.5f, 1.1f, .08f), Mat("SalvageSign", new Color(.75f, .62f, .1f), .2f), false, 1f);
            foreach (int s in new[] { -1, 1 }) Block(root, "Gate post", new Vector3(y.minX + 24.5f + s * 3.6f, 2.1f, y.minZ), new Vector3(.25f, 4.2f, .25f), steel, true, 1f);
            Beam(root, "Gate header", new Vector3(y.minX + 20.9f, 4.1f, y.minZ), new Vector3(y.minX + 28.1f, 4.1f, y.minZ), .2f, steel);
            SignText(gateSign, "BAD BOY SALVAGE", new Vector3(0, .12f, -.05f), 0, .06f, new Color(.08f, .06f, .04f));
            SignText(gateSign, "WE BUY ANYTHING · NO QUESTIONS", new Vector3(0, -.3f, -.05f), 0, .022f, new Color(.08f, .06f, .04f));

            // Container maze (x -56..-26, z 22..48): rows with staggered gaps make loops; a few stacked two high.
            var maze = Group(root, "Container maze");
            int paint = 0;
            void Row(float z, float yaw, params float[] xs) { foreach (var x in xs) Container(maze, new Vector3(x, 0, z), yaw, paint++); }
            Row(24f, 90, -53f, -46.5f, -34f, -27.5f);
            Row(30.5f, 90, -50f, -37.5f, -31f);
            Container(maze, new Vector3(-44f, 0, 30.5f), 0, 3);
            Row(37f, 90, -55f, -48.5f, -42f, -29f);
            Row(43.5f, 90, -51f, -38f, -31.5f);
            foreach (var (x, z) in new[] { (-53f, 24f), (-48.5f, 37f), (-38f, 43.5f) }) Container(maze, new Vector3(x, 0, z), 90, paint++, 2.6f);
            Container(maze, new Vector3(-58f, 0, 31f), 0, paint++);
            Container(maze, new Vector3(-24.5f, 0, 33.5f), 0, paint++);
            // One container stands open with its doors swung back: the hiding spot is its dark back end.
            // One container (door end north) is a hiding spot: in through the cracked doors, into the dark.
            var spot = ExpansionKit.Hide(gameplay, "Salvage shipping container", new Vector3(-44f, 0, 32.9f), 0, new Vector3(0, .08f, 1.6f), new Vector3(0, .08f, -.4f),
                new Vector3(0, 1.1f, 1f), new Vector3(2.2f, 2.2f, 1.4f));
            Marker("LockerExit_" + spot.name, spot.entryPoint.position);
            YardMarker(new Vector3(-40f, .03f, 33.7f));
            YardMarker(new Vector3(-50f, .03f, 40.2f));
            YardMarker(new Vector3(-33f, .03f, 27.2f));

            // Crushed cars stacked three high (x -58..-50, z 12..20).
            var crush = Group(root, "Crushed cars");
            var models = new[] { "benz", "greensuv", "jeep", "orangemusclecar", "vette", "truck" };
            int m = 0;
            foreach (var (x, z) in new[] { (-56f, 14f), (-56f, 19.5f), (-50.5f, 14f) })
                for (int level = 0; level < 3 - (x > -52f ? 1 : 0); level++)
                {
                    var car = Group(crush, "Crushed car stack piece"); car.position = new Vector3(x + Rand(-.2f, .2f), level * .44f, z + Rand(-.2f, .2f)); car.rotation = Quaternion.Euler(0, 90 + Rand(-8, 8), 0);
                    Car(car, models[m++ % models.Length], car.position, car.eulerAngles.y, 4.4f);
                    if (car.childCount > 0) car.GetChild(0).localScale = new Vector3(1f, .3f, 1f);   // flattened (its collider scales with it)
                }
            YardMarker(new Vector3(-53f, .03f, 21.5f));

            // The crane over the scrap pile (the PolyHaven gantry crane on two legs).
            var craneRoot = Group(root, "Overhead crane");
            foreach (int s in new[] { -1, 1 }) Block(craneRoot, "Crane leg", new Vector3(-47f + s * 6.0f, 3.5f, 50f), new Vector3(.45f, 7f, .45f), Mat("CraneYellow", new Color(.85f, .62f, .08f), .3f, .3f), true, 1f);
            Flintprop("overhead_crane", craneRoot, new Vector3(-47f, 7.6f, 49.2f), 0, 1f, false, Mat("CraneYellow", new Color(.85f, .62f, .08f), .3f, .3f));
            for (int i = 0; i < 6; i++) Block(craneRoot, "Scrap pile", new Vector3(-47f + Rand(-3, 3), .3f + i * .25f, 53f + Rand(-1.5f, 1.5f)), new Vector3(Rand(1.4f, 2.6f), .5f, Rand(1, 2)), rust, true, 1.5f, Rand(0, 90));
            YardMarker(new Vector3(-43f, .03f, 47f));

            // Tyre stacks and the pipe rack (a vault: guests go over, Diddy goes round).
            for (int i = 0; i < 10; i++) Prop("Assets/DetroitModularHomes2026/Generated/Prefabs/DHI_Tire_Stack.prefab", root, new Vector3(-30f + (i % 5) * .75f, 0, 54f + (i / 5) * .8f), Rand(0, 360));
            YardMarker(new Vector3(-27f, .03f, 52f));
            var pipes = ProjectSetup.CreateSceneVaultObstacle(new Vector3(-36f, .53f, 52f), Quaternion.identity, rust);
            pipes.transform.SetParent(gameplay, true);
            UnityEngine.Object.DestroyImmediate(pipes.transform.GetChild(0).gameObject);
            Block(pipes.transform, "Pipe rack", Vector3.zero, new Vector3(3.2f, 1.05f, .5f), rust, true, 1f);
            for (int i = 0; i < 3; i++) Flintprop("modular_pipes", pipes.transform, new Vector3(-36f + (i - 1) * 1.1f, .05f, 52f), 0, .42f, false, rust);
            foreach (int sign in new[] { -1, 1 }) Marker("VaultLanding_salvage_" + sign, new Vector3(-36f, .08f, 52f + sign * 1.6f));
            Flintprop("portable_generator", root, new Vector3(-40.5f, 0, 55.5f), 30, 1f, true, Mat("GeneratorRed", new Color(.6f, .1f, .08f), .35f, .3f));
            Flintprop("portable_welding_cart", root, new Vector3(-21f, 0, 38f), 200, 1f, true, Mat("WeldingCart", new Color(.25f, .3f, .4f), .35f, .4f));

            SiteOffice(root);

            // Work lights on poles.
            foreach (var p in new[] { new Vector3(-55f, 0, 28f), new Vector3(-33f, 0, 46f), new Vector3(-22f, 0, 18f), new Vector3(-52f, 0, 55f) })
            {
                Flintprop("telephone-pole-01", root, p, Rand(0, 360), .75f, true);
                var flood = ExpansionKit.Light(root, "Shutter flood", Vector3.zero, new Color(1f, .78f, .45f), 48f, 30f, LightType.Spot, true, 112f, new Vector3(62, Rand(0, 360), 0));
                flood.transform.position = p + Vector3.up * 7.1f;
            }
            Pickup("Salvage_Bat", PickupItemType.BaseballBat, new Vector3(-28.5f, .78f, 40f));
            Pickup("Salvage_Oil", PickupItemType.BabyOil, new Vector3(-51f, .78f, 46.5f));
            Flintprop("sign-private-property", root, new Vector3(y.minX + 19.5f, 0, y.minZ - .3f), 180, 1f, false);
        }

        // A portable site office: a real room with a door, the yard's CCTV-less desk, a locker to hide in.
        static void SiteOffice(Transform parent)
        {
            var root = Group(parent, "Site office trailer");
            var center = new Vector3(-21f, 0, 46f);
            const float W = 8f, D = 3.4f, H = 2.7f, floor = .3f;
            var cladding = Mat("TrailerCladding", new Color(.78f, .78f, .74f), .25f, .1f, corrugated.GetTexture("_BaseMap"), corrugated.GetTexture("_BumpMap"));
            Block(root, "Trailer floor", center + new Vector3(0, floor * .5f, 0), new Vector3(W, floor, D), Mat("TrailerFloor", new Color(.3f, .28f, .25f), .2f), true, 1f);
            Block(root, "Trailer roof", center + new Vector3(0, floor + H + .06f, 0), new Vector3(W + .2f, .12f, D + .2f), cladding, true, 2f);
            // Walls: the door is on the south face (toward the yard), at x -19.5 (local +1.5), 1.2 m wide; windows are glazing.
            float t = .1f;
            Block(root, "Back wall", center + new Vector3(0, floor + H * .5f, D * .5f - t * .5f), new Vector3(W, H, t), cladding, true, 2f);
            foreach (int s in new[] { -1, 1 }) Block(root, "End wall", center + new Vector3(s * (W * .5f - t * .5f), floor + H * .5f, 0), new Vector3(t, H, D), cladding, true, 2f);
            float doorX = 1.5f, doorW = 1.2f;
            float leftLen = W * .5f + doorX - doorW * .5f, rightLen = W * .5f - doorX - doorW * .5f;
            Block(root, "Front wall west", center + new Vector3(-W * .5f + leftLen * .5f, floor + H * .5f, -D * .5f + t * .5f), new Vector3(leftLen, H, t), cladding, true, 2f);
            Block(root, "Front wall east", center + new Vector3(W * .5f - rightLen * .5f, floor + H * .5f, -D * .5f + t * .5f), new Vector3(rightLen, H, t), cladding, true, 2f);
            Block(root, "Door header", center + new Vector3(doorX, floor + 2.45f, -D * .5f + t * .5f), new Vector3(doorW, H - 2.2f, t), cladding, true, 1f);
            var glassMat = Mat("TrailerGlass", new Color(.3f, .38f, .42f, .45f), .9f);
            foreach (float wx in new[] { -2.6f, -.6f }) Block(root, "Window", center + new Vector3(wx, floor + 1.55f, -D * .5f - .01f), new Vector3(1.1f, .8f, .02f), glassMat, false, 1f, 0, false);
            // Steps up to the door.
            Block(root, "Step", center + new Vector3(doorX, .075f, -D * .5f - .3f), new Vector3(1.5f, .15f, .6f), Mat("TrailerStep", new Color(.35f, .35f, .35f), .3f, .5f), true, 1f);
            var door = ProjectSetup.CreateSceneDoor(center + new Vector3(doorX - doorW * .5f, floor, -D * .5f + t * .5f), Quaternion.identity, Mat("TrailerDoor", new Color(.55f, .55f, .52f), .3f, .3f));
            door.transform.SetParent(gameplay, true);
            var leaf = door.hingePivot.GetChild(0); leaf.localPosition = new Vector3(doorW * .5f, 1.05f, 0); leaf.localScale = new Vector3(doorW - .04f, 2.1f, .06f);
            door.openAngleYaw = 90f;   // swings in
            Marker("DoorOutside_salvage_office", center + new Vector3(doorX, .25f, -D * .5f - 1f));
            Marker("DoorInside_salvage_office", center + new Vector3(doorX, floor + .08f, -D * .5f + .9f));
            // Inside: desk, chair, files, a locker.
            Prop("Assets/DetroitModularHomes2026/Generated/Prefabs/DMH124_Home_Desk_V2.prefab", root, center + new Vector3(-2.4f, floor, .9f), 180);
            Prop("Assets/DetroitModularHomes2026/Generated/Prefabs/DMH125_Home_Chair_V2.prefab", root, center + new Vector3(-2.4f, floor, .2f), 0, 1f, false);
            Prop(AfterPartyAssets.DispensaryProp("SafeTall"), root, center + new Vector3(-3.5f, floor, -.9f), 90);
            var spot = ExpansionKit.Hide(gameplay, "Salvage office locker", center + new Vector3(3.55f, floor, .6f), 270f, new Vector3(0, .08f, 1f), new Vector3(0, .08f, 0),
                new Vector3(0, 1f, .5f), new Vector3(1f, 2f, 1f));
            var lockerMat = Mat("OfficeLocker", new Color(.25f, .35f, .3f), .4f, .5f);
            var body = ModelKit.Part(spot.transform, "Locker body", ModelKit.RoundedBox("AP_LockerBody", new Vector3(.8f, 1.95f, .55f), .02f), lockerMat, new Vector3(0, .98f, 0));
            body.AddComponent<BoxCollider>();
            for (int i = 0; i < 5; i++) Block(spot.transform, "Louver", new Vector3(0, 1.55f + i * .06f, .28f), new Vector3(.45f, .02f, .02f), black, false, 1f, 0, false);
            Marker("LockerExit_" + spot.name, spot.entryPoint.position);
            InteriorMarker(center + new Vector3(0, floor, 0));
            Pickup("Salvage_Office_Medkit", PickupItemType.Medkit, center + new Vector3(-2.4f, floor + .95f, .95f));
            PointLight(root, "Interior downward light trailer", center + new Vector3(0, floor + 2.45f, 0), new Color(.9f, .95f, 1f), 2.2f, 6f);
            Porch(root, center + new Vector3(doorX + .9f, floor + 2.3f, -D * .5f - .25f), 180, "Rear service door lamp", new Color(1f, .75f, .45f));
            root.gameObject.AddComponent<ProjectHollywood.Audio.IndoorShelter>();
        }

        // ---------------------------------------------------------------- the party lot

        static void PartyLot()
        {
            var a = L.PartyLotArea; var root = partyRoot;
            Block(root, "Party lot trampled lawn", new Vector3((a.minX + a.maxX) * .5f, .004f, (a.minZ + a.maxZ) * .5f), new Vector3(a.maxX - a.minX, .01f, a.maxZ - a.minZ), dirt, false, 4f, 0, false);
            var stageMat = Mat("StageDeck", new Color(.07f, .07f, .08f), .35f);
            var truss = Mat("StageTruss", new Color(.6f, .62f, .65f), .6f, .8f);
            // The stage: a 10 x 6 m deck 1 m up, stairs at both ends, truss and a DJ booth.
            var stage = Group(root, "Party stage"); var s0 = new Vector3(4f, 0, 51f);
            Block(stage, "Stage deck", s0 + new Vector3(0, .5f, 0), new Vector3(10f, 1f, 6f), stageMat, true, 2f);
            foreach (int side in new[] { -1, 1 })
                for (int i = 0; i < 5; i++)
                    Block(stage, "Stage stair", s0 + new Vector3(side * (5f + .15f + i * .3f), .1f + (4 - i) * .2f * .5f, -1.4f), new Vector3(.3f, .2f + (4 - i) * .2f, 2.2f), stageMat, true, 1f);
            foreach (int sx in new[] { -1, 1 }) foreach (int sz in new[] { -1, 1 })
                Block(stage, "Truss tower", s0 + new Vector3(sx * 4.8f, 3.5f, sz * 2.8f), new Vector3(.3f, 5f, .3f), truss, true, 1f);
            foreach (int sz in new[] { -1, 1 }) Block(stage, "Truss span", s0 + new Vector3(0, 6.1f, sz * 2.8f), new Vector3(9.9f, .3f, .3f), truss, false, 1f);
            Block(stage, "DJ booth", s0 + new Vector3(0, 1.5f, 1f), new Vector3(2.6f, 1f, .9f), Mat("DJBooth", new Color(.12f, .12f, .14f), .5f), true, 1f);
            Block(stage, "DJ booth glow strip", s0 + new Vector3(0, 1.8f, .54f), new Vector3(2.5f, .06f, .02f), glow, false, 1f, 0, false);
            Block(stage, "Backdrop", s0 + new Vector3(0, 3.5f, 2.9f), new Vector3(9.6f, 5f, .1f), Mat("Backdrop", new Color(.04f, .03f, .05f), .2f), true, 2f);
            SignText(stage, "THE AFTER-PARTY", s0 + new Vector3(0, 4.7f, 2.83f) - stage.position, 0, .11f, new Color(1f, .4f, .9f));
            SignText(stage, "NO PHONES · NO SNITCHES · NO LEAVING", s0 + new Vector3(0, 4.1f, 2.83f) - stage.position, 0, .035f, new Color(1f, .9f, .7f));
            foreach (int side in new[] { -1, 1 }) SpeakerStack(stage, s0 + new Vector3(side * 3.8f, 1f, -1.9f));
            foreach (int side in new[] { -1, 1 }) SpeakerStack(stage, s0 + new Vector3(side * 6.4f, 0f, -3.6f));
            var magenta = ExpansionKit.Light(stage, "Stage wash magenta", Vector3.zero, new Color(1f, .2f, .8f), 75f, 34f, LightType.Spot, true, 70f, new Vector3(55, 160, 0));
            magenta.transform.position = s0 + new Vector3(-4.5f, 6f, -2.6f); magenta.transform.rotation = Quaternion.LookRotation(new Vector3(4f, 0, 38f) - magenta.transform.position);
            var cyan = ExpansionKit.Light(stage, "Stage wash cyan", Vector3.zero, new Color(.2f, .7f, 1f), 65f, 34f, LightType.Spot, false, 70f, new Vector3(55, 200, 0));
            cyan.transform.position = s0 + new Vector3(4.5f, 6f, -2.6f); cyan.transform.rotation = Quaternion.LookRotation(new Vector3(6f, 0, 36f) - cyan.transform.position);
            PointLight(stage, "Stage fill", s0 + new Vector3(0, 3f, 0), new Color(.8f, .4f, 1f), 3.5f, 10f);
            hunterSpawns.Add((s0 + new Vector3(0, 1.08f, -.5f), 180f));
            InteriorMarker(s0 + new Vector3(2.6f, 1f, .2f));
            YardMarker(new Vector3(9.5f, .03f, 45.5f));

            // Porta-johns along the west edge: the classic place to hide.
            for (int i = 0; i < 3; i++) PortaJohn(root, new Vector3(-6.6f, 0, 22f + i * 1.45f), 90f, i);
            // Food truck and cart, picnic tables, coolers, fire barrels.
            TacoTruck(Car(root, "truck", new Vector3(-4f, 0, 15.5f), 0, 7f));
            Flintprop("food-cart", root, new Vector3(1.5f, 0, 18.5f), 200);
            YardMarker(new Vector3(-1.5f, .03f, 20.5f));
            foreach (var (x, z, yaw) in new[] { (4f, 26f, 10f), (9f, 29f, -20f), (3f, 33f, 80f), (12f, 24f, 30f), (14f, 36f, -5f) })
                kit.Spawn("DHB_Table_Picnic", root, new Vector3(x, 0, z), Quaternion.Euler(0, yaw, 0));
            foreach (var p in new[] { new Vector3(7f, 0, 34f), new Vector3(15.5f, 0, 28.5f), new Vector3(-1f, 0, 38f) }) FireBarrel(root, p);
            Flintprop("vending-machine", root, new Vector3(17.6f, 0, 18f), 270);
            // VIP tent (open sides) by the stage.
            var tent = Group(root, "VIP tent"); var t0 = new Vector3(15f, 0, 46f);
            foreach (int sx in new[] { -1, 1 }) foreach (int sz in new[] { -1, 1 }) Block(tent, "Tent pole", t0 + new Vector3(sx * 2.4f, 1.3f, sz * 2.4f), new Vector3(.08f, 2.6f, .08f), truss, true, 1f);
            Block(tent, "Tent roof", t0 + new Vector3(0, 2.7f, 0), new Vector3(5.2f, .1f, 5.2f), Mat("TentCanvas", new Color(.85f, .82f, .78f), .1f), false, 2f);
            kit.Spawn("DHB_Chair_Shell", tent, t0 + new Vector3(-1, 0, .5f), Quaternion.Euler(0, 160, 0));
            kit.Spawn("DHB_Chair_Shell", tent, t0 + new Vector3(1, 0, .8f), Quaternion.Euler(0, 200, 0));
            PointLight(tent, "Tent fairy lights", t0 + new Vector3(0, 2.4f, 0), new Color(1f, .75f, .5f), 2.4f, 7f);
            YardMarker(t0 + new Vector3(0, .03f, -1.2f));
            // String lights across the lot.
            StringLights(root, new Vector3(-8f, 0, 12f), new Vector3(18f, 0, 40f));
            StringLights(root, new Vector3(18f, 0, 12f), new Vector3(-8f, 0, 40f));
            Pickup("Party_Medkit", PickupItemType.Medkit, t0 + new Vector3(1.6f, .8f, 1.6f));
            Pickup("Party_Oil", PickupItemType.BabyOil, new Vector3(12.5f, .78f, 24.5f));
            PartyLotCover(root);
        }

        // Balance (bot benchmark 2026-10-26: Diddy won every After-Party match, most chases ending in the open lot): cover that
        // breaks his sightlines across the lawn, two more porta-johns to vanish into, and a crowd barrier guests vault and he
        // has to go round.
        static void PartyLotCover(Transform root)
        {
            var cover = Group(root, "Sightline cover");
            // Speaker walls: three stacks side by side, 2.2 m tall, standing between the tables and the stage.
            // (SpeakerStack places in world space under an unmoved parent; a wall runs along x, or along z when `along` is set.)
            foreach (var (x, z, along) in new[] { (-4f, 33f, false), (10.5f, 39f, false), (16f, 22f, true) })
            {
                var wall = Group(cover, "Speaker wall");
                for (int i = -1; i <= 1; i++) SpeakerStack(wall, new Vector3(x + (along ? 0 : i * 1.02f), 0, z + (along ? i * 1.02f : 0)));
            }
            for (int i = 0; i < 2; i++) PortaJohn(root, new Vector3(6.2f + i * 1.45f, 0, 41.8f), 180f, 3 + i);
            // A crowd barrier across the front of the stage: guests vault it, Diddy goes round.
            var barrier = ProjectSetup.CreateSceneVaultObstacle(new Vector3(-1.5f, .53f, 42.5f), Quaternion.identity, steel);
            barrier.transform.SetParent(gameplay, true);
            UnityEngine.Object.DestroyImmediate(barrier.transform.GetChild(0).gameObject);
            Block(barrier.transform, "Crowd barrier", Vector3.zero, new Vector3(3.2f, 1.05f, .45f), Mat("CrowdBarrier", new Color(.55f, .57f, .6f), .5f, .7f), true, 1f);
            foreach (int sign in new[] { -1, 1 }) Marker("VaultLanding_crowd_" + sign, new Vector3(-1.5f, .08f, 42.5f + sign * 1.6f));
        }

        static void SpeakerStack(Transform parent, Vector3 floorAt)
        {
            var cab = Mat("SpeakerCab", new Color(.11f, .12f, .14f), .30f); var cone = Mat("SpeakerCone", new Color(.28f, .29f, .31f), .38f, .08f);
            for (int i = 0; i < 2; i++)
            {
                var c = floorAt + Vector3.up * (.55f + i * 1.1f);
                var cabinet = Block(parent, "Speaker cabinet", c, new Vector3(1f, 1.08f, .8f), cab, true, 1f);
                cabinet.GetComponent<MeshFilter>().sharedMesh = AfterPartySpeakerShapes.CabinetAsset();
                foreach (float yy in new[] { -.22f, .22f })
                    ModelKit.Part(parent, "Woofer", AfterPartySpeakerShapes.WooferAsset(), cone,
                        c + new Vector3(0, yy, -.41f) - parent.position, new Vector3(-90, 0, 0));
            }
        }

        static void PortaJohn(Transform parent, Vector3 at, float yaw, int i)
        {
            var blue = Mat("PortaJohnBlue", new Color(.1f, .3f, .65f), .45f); var white = Mat("PortaJohnRoof", new Color(.85f, .86f, .88f), .4f);
            var spot = ExpansionKit.Hide(gameplay, "Porta-john " + (i + 1), at, yaw, new Vector3(0, .08f, 1.2f), new Vector3(0, .08f, 0), new Vector3(0, 1.1f, .6f), new Vector3(1.2f, 2.2f, 1.1f));
            var body = ModelKit.Part(spot.transform, "Porta-john body", ModelKit.RoundedBox("AP_PortaJohnBody", new Vector3(1.12f, 2.25f, 1.12f), .05f), blue, new Vector3(0, 1.125f, 0));
            body.AddComponent<BoxCollider>();
            ModelKit.Part(spot.transform, "Porta-john roof", ModelKit.RoundedBox("AP_PortaJohnRoof", new Vector3(1.2f, .14f, 1.2f), .06f), white, new Vector3(0, 2.3f, 0));
            ModelKit.Part(spot.transform, "Porta-john door", ModelKit.RoundedBox("AP_PortaJohnDoor", new Vector3(.82f, 1.95f, .04f), .02f), blue, new Vector3(0, 1.05f, .57f));
            Block(spot.transform, "Occupied latch", new Vector3(.28f, 1.15f, .6f), new Vector3(.08f, .05f, .02f), Mat("LatchRed", new Color(.75f, .1f, .08f), .4f), false, 1f, 0, false);
            Marker("LockerExit_" + spot.name, spot.entryPoint.position);
        }

        static void FireBarrel(Transform parent, Vector3 at)
        {
            var barrel = ModelKit.Part(parent, "Fire barrel", ModelKit.Lathe("AP_Barrel", new[] { new Vector2(0, 0), new Vector2(.29f, 0), new Vector2(.3f, .05f), new Vector2(.3f, .85f), new Vector2(.29f, .9f), new Vector2(.27f, .9f), new Vector2(.27f, .2f), new Vector2(0, .2f) }, 20), rust, at - parent.position);
            var barrelCol = barrel.AddComponent<CapsuleCollider>(); barrelCol.center = new Vector3(0, .45f, 0); barrelCol.radius = .3f; barrelCol.height = .9f;
            Block(parent, "Embers", at + Vector3.up * .82f, new Vector3(.46f, .04f, .46f), Mat("Embers", new Color(.6f, .2f, .05f), .2f, 0, null, null, null, new Color(4f, 1.2f, .2f)), false, 1f, 0, false);
            PointLight(parent, "Fire barrel glow", at + Vector3.up * 1.3f, new Color(1f, .5f, .2f), 3.2f, 8f);
        }

        static void StringLights(Transform parent, Vector3 a, Vector3 b)
        {
            var bulb = Mat("StringBulb", new Color(1f, .85f, .55f), .3f, 0, null, null, null, new Color(2.2f, 1.5f, .7f));
            foreach (var p in new[] { a, b }) Block(parent, "String light pole", p + Vector3.up * 2.5f, new Vector3(.12f, 5f, .12f), darkWood, true, 1f);
            int n = Mathf.RoundToInt((b - a).magnitude / .9f);
            var bulbMesh = ModelKit.Lathe("AP_Bulb", new[] { new Vector2(0, -.05f), new Vector2(.035f, -.03f), new Vector2(.035f, .02f), new Vector2(0, .05f) }, 8);
            for (int i = 1; i < n; i++)
            {
                float t = i / (float)n; var p = Vector3.Lerp(a, b, t) + Vector3.up * (4.8f - Mathf.Sin(t * Mathf.PI) * 1.1f);
                ModelKit.Part(parent, "Bulb", bulbMesh, bulb, p - parent.position, null, null, false);
            }
            for (int i = 1; i <= 3; i++) PointLight(parent, "String light glow", Vector3.Lerp(a, b, i / 4f) + Vector3.up * 3.9f, new Color(1f, .78f, .5f), 2.6f, 9f);
        }

        // ---------------------------------------------------------------- courts and garden

        static void CourtsAndGarden()
        {
            var root = outdoorRoot;
            // The courts (east, behind the alley).
            var c = L.CourtsArea; var courts = Group(root, "The courts");
            var courtMat = Mat("CourtAsphalt", new Color(.2f, .32f, .3f), .25f, 0, asphalt.GetTexture("_BaseMap"));
            Block(courts, "Basketball court", new Vector3((c.minX + c.maxX) * .5f + .5f, .02f, -26f), new Vector3(15f, .04f, 26f), courtMat, false, 4f, 0, false);
            var line = Mat("CourtLine", new Color(.9f, .9f, .85f), .3f);
            foreach (float z in new[] { -38.8f, -13.2f }) Block(courts, "Baseline", new Vector3(52f, .045f, z), new Vector3(14f, .01f, .08f), line, false, 1f, 0, false);
            Block(courts, "Half court line", new Vector3(52f, .045f, -26f), new Vector3(14f, .01f, .08f), line, false, 1f, 0, false);
            foreach (var (z, yaw) in new[] { (-38f, 0f), (-14f, 180f) }) kit.Spawn("DHB_Hoop", courts, new Vector3(52f, 0, z), Quaternion.Euler(0, yaw, 0));
            ChainFence(courts, "Court fence east", new Vector3(c.maxX, 0, -40f), new Vector3(c.maxX, 0, -12f), (12f, 15.5f));
            ChainFence(courts, "Court fence north", new Vector3(c.maxX, 0, -12f), new Vector3(c.minX + 1f, 0, -12f), (5f, 8.5f));
            // Bleachers on the west side: three steps you can stand on, open underneath at the ends.
            var bleach = Group(courts, "Bleachers");
            for (int i = 0; i < 3; i++)
                Block(bleach, "Bleacher step", new Vector3(45.6f + i * .9f, (.35f + .35f * i) * .5f, -30f), new Vector3(.9f, .35f + .35f * i, 9f), Mat("BleacherAlu", new Color(.5f, .52f, .54f), .3f, .2f), true, 1f);
            YardMarker(new Vector3(50f, .03f, -45f)); YardMarker(new Vector3(57f, .03f, -24f));
            var locker = ExpansionKit.Hide(gameplay, "Courts equipment locker", new Vector3(59.3f, 0, -44f), 270f, new Vector3(0, .08f, 1.05f), new Vector3(0, .08f, 0), new Vector3(0, 1f, .5f), new Vector3(1.4f, 2f, 1f));
            var lockerBody = ModelKit.Part(locker.transform, "Locker body", ModelKit.RoundedBox("AP_CourtLocker", new Vector3(1.3f, 1.9f, .6f), .03f), Mat("CourtLocker", new Color(.55f, .12f, .1f), .4f, .4f), new Vector3(0, .95f, 0));
            lockerBody.AddComponent<BoxCollider>();
            Marker("LockerExit_" + locker.name, locker.entryPoint.position);
            kit.Spawn("DHB_Toy_Slide", courts, new Vector3(55f, 0, -53f), Quaternion.Euler(0, 200, 0));
            Flintprop("street-bench", courts, new Vector3(46f, 0, -50f), 90);
            Flintprop("drinking-fountain", courts, new Vector3(45.6f, 0, -20f), 90);
            foreach (var p in new[] { new Vector3(45f, 0, -40f), new Vector3(45f, 0, -14f) })
            {
                Flintprop("telephone-pole-02", courts, p, 0, .7f, true);
                var flood = ExpansionKit.Light(courts, "Shutter flood", Vector3.zero, new Color(.85f, .9f, 1f), 48f, 30f, LightType.Spot, true, 110f, new Vector3(62, 90, 0));
                flood.transform.position = p + Vector3.up * 6.6f;
            }
            Pickup("Courts_Bat", PickupItemType.BaseballBat, new Vector3(46.5f, .78f, -36.5f));

            // The community garden (west, behind the alley): raised beds in rows, a picket fence, the tool shed.
            var g = L.GardenArea; var garden = Group(root, "Community garden");
            Block(garden, "Garden mulch", new Vector3((g.minX + g.maxX) * .5f, .006f, (g.minZ + g.maxZ) * .5f), new Vector3(g.maxX - g.minX, .012f, g.maxZ - g.minZ), dirt, false, 4f, 0, false);
            for (int row = 0; row < 4; row++) for (int col = 0; col < 2; col++)
            {
                var p = new Vector3(-56f + col * 6f, 0, -16f - row * 5.5f);
                var bed = kit.Spawn("DHB_Garden_Raised", garden, p, Quaternion.Euler(0, 90, 0), null, null, "Raised bed", false);
                var box = Block(garden, "Raised bed collision", p + Vector3.up * .25f, new Vector3(1.2f, .5f, 2.4f), wood, true, 1f); box.GetComponent<Renderer>().enabled = false;
                if (rng.NextDouble() < .5) kit.Spawn("DHB_Flowers_A", garden, p + Vector3.up * .3f, Quaternion.identity, null, null, null, false);
            }
            for (int i = 0; i < 3; i++) Block(garden, "Compost bin", new Vector3(-58.5f, .5f, -10.5f - i * 1.3f), new Vector3(1.1f, 1f, 1.1f), darkWood, true, 1f);
            Flintprop("garden_gnome", garden, new Vector3(-50f, 0, -28f), 140, 1f, false, Mat("Gnome", new Color(.75f, .2f, .15f), .4f));
            var shed = ExpansionKit.Hide(gameplay, "Garden tool shed", new Vector3(-51f, 0, -52f), 0f, new Vector3(0, .08f, 1.9f), new Vector3(0, .08f, -.2f), new Vector3(0, 1.1f, 1.2f), new Vector3(2.4f, 2.2f, 1.4f));
            var shedBody = kit.Spawn("DHB_Shed_Metal", shed.transform, Vector3.zero, Quaternion.identity, null, null, "Tool shed", false);
            var shedBox = shed.gameObject.AddComponent<BoxCollider>(); shedBox.center = new Vector3(0, 1.1f, 0); shedBox.size = new Vector3(2.4f, 2.2f, 1.9f);
            if (!shedBody) Block(shed.transform, "Shed body", new Vector3(0, 1.1f, 0), new Vector3(2.4f, 2.2f, 1.9f), corrugated, false, 1f);
            Marker("LockerExit_" + shed.name, shed.entryPoint.position);
            kit.Spawn("DHB_HoseReel", garden, new Vector3(-48.5f, 0, -50.5f), Quaternion.Euler(0, 90, 0));
            kit.Spawn("DHB_Lumber_Pile", garden, new Vector3(-57f, 0, -46f), Quaternion.Euler(0, 15, 0));
            YardMarker(new Vector3(-50f, .03f, -45.5f)); YardMarker(new Vector3(-53f, .03f, -24f));
            Pickup("Garden_Medkit", PickupItemType.Medkit, new Vector3(-48f, .78f, -53f));
            foreach (var p in new[] { new Vector3(-45f, 0, -30f), new Vector3(-45f, 0, -54f) }) StreetLamp(garden, p, 180);
        }

        // ---------------------------------------------------------------- street furniture

        static void StreetDressing()
        {
            var root = Group(streets, "Street furniture");
            for (float x = -58f; x <= 58f; x += 19f)
            {
                // The Flint pole's arm runs along its local -x: turned to hang over the road.
                StreetLamp(root, new Vector3(x, .11f, L.AveHalfWidth + .6f), 270);
                StreetLamp(root, new Vector3(x + 9.5f, .11f, -L.AveHalfWidth - .6f), 90);
            }
            // Palms down both sides of the Ave, between the lamps.
            for (float x = -54f; x <= 58f; x += 19f)
            {
                if (Mathf.Abs(x + 47f) > 4f) PalmUplight(root, Palm(root, new Vector3(x - 4.5f, .11f, -L.AveHalfWidth - 1.3f), Rand(13f, 17f), true), Vector3.right);
                if (Mathf.Abs(x + 5f + 10.5f) > 4f) PalmUplight(root, Palm(root, new Vector3(x + 5f, .11f, L.AveHalfWidth + 1.3f), Rand(13f, 17f), true), Vector3.left);   // not in front of the billboard
            }
            foreach (float z in new[] { -18f, -36f, -54f }) { StreetLamp(root, new Vector3(-L.FreakHalfWidth - .5f, .02f, z), 180); StreetLamp(root, new Vector3(L.FreakHalfWidth + .5f, .02f, z - 9f), 0); }
            Flintprop("bus-stop-shelter", root, new Vector3(-47f, .11f, -L.AveHalfWidth - 1.3f), 90, 1f, true);
            Flintprop("fire-hydrant", root, new Vector3(-12f, .11f, L.AveHalfWidth + .5f), 0, 1f, false);
            Flintprop("fire-hydrant", root, new Vector3(12f, .11f, -L.AveHalfWidth - .5f), 0, 1f, false);
            Flintprop("trash-can", root, new Vector3(-20f, .11f, L.AveHalfWidth + .9f), 0);
            Flintprop("trash-can", root, new Vector3(36f, .11f, L.AveHalfWidth + 1f), 0);
            Flintprop("newspaper-box", root, new Vector3(20.5f, .11f, L.AveHalfWidth + 1.1f), 180);
            Flintprop("mailbox-cluster", root, new Vector3(-7.5f, .11f, -L.AveHalfWidth - 1.6f), 0);
            Flintprop("utility-box", root, new Vector3(-58f, .11f, L.AveHalfWidth + 1.4f), 180);
            for (int i = 0; i < 4; i++) Flintprop("traffic-cone", root, new Vector3(-2f + i * 1.2f, .02f, -60f), Rand(0, 90), 1f, false);
            Flintprop("construction-sign", root, new Vector3(2.2f, .02f, -58.5f), 180, 1f, true);
            Flintprop("guardrail-segment", root, new Vector3(0, .02f, -63f), 0, 1f, true);
            // Parked cars along the Ave's kerbs (cover from the party lot's sightlines).
            var models = new[] { "benz", "greensuv", "jeep", "orangemusclecar", "vette" };
            int m = 0;
            // (-52 south, 8 and 36 north: more to duck behind along the Ave, added for balance.)
            foreach (var (x, side) in new[] { (-40f, 1), (-24f, 1), (-15f, -1), (26f, -1), (44f, -1), (52f, 1), (-52f, -1), (8f, 1), (36f, 1) })
                Car(root, models[m++ % models.Length], new Vector3(x, 0, side * (L.AveHalfWidth - 1.25f)), side > 0 ? 90 : 270, 4.6f);
            foreach (var (z, side) in new[] { (-30f, -1), (-49f, 1), (-20f, 1), (-41f, -1) })
                Car(root, models[m++ % models.Length], new Vector3(side * (L.FreakHalfWidth - 1.2f), 0, z), 0, 4.6f);
        }
    }

}
#endif
