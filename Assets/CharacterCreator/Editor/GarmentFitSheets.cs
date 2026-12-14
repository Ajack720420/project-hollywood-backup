using System.Linq;
using SlopCreator.CharacterCreator;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SlopCreator.Characters.Editor
{
    static class GarmentFitSheets
    {
        const string Tee = "tee_greedy_block_party";
        const string Shorts = "shorts_sike_court";
        const string Shoes = "sneakers_lowtop_leather";

        static CharacterRecipe Outfit(string body, string profile = "")
        {
            bool female = body == "Female";
            var r = CharacterCreatorController.DefaultRecipe(body);
            // Keep the fit fixture on the same base body when creator presets change.
            r.shapes.RemoveAll(value => value.name.StartsWith("Body", System.StringComparison.Ordinal));
            r.skinTone = female ? .70f : .77f;
            r.hair.style = female ? "cornrows" : "twists";
            CreatorCatalog.ApplyPaintedDefaults(r.hair, r.hair.style);
            r.outfit.Add(new OutfitSetting { id = Tee, colorway = female ? "Cherry Pop" : "Bone", fit = profile });
            r.outfit.Add(new OutfitSetting { id = Shorts, colorway = female ? "Eastside Teal" : "Royal", fit = profile });
            r.outfit.Add(new OutfitSetting { id = Shoes, colorway = "Triple White" });
            return r;
        }

        static void Shape(CharacterRecipe r, string name, float value) =>
            r.shapes.Add(new ShapeValue { name = name, value = value });

        static void Shot(PreviewSheet sheet, GameObject go, float angle, float aim = 1.13f)
        {
            var view = Quaternion.Euler(0f, angle, 0f) * new Vector3(0f, .017f, 2.91f);
            var hips = PreviewSheet.Bone(go, HumanBodyBones.Hips);
            sheet.Add(new Vector3(hips.x, hips.y+aim-1f, hips.z), view, 28f);
        }

        public static void Turnarounds(Scene scene, Camera cam, HairLibrary hair, string path)
        {
            var male = Outfit("Male");
            var female = Outfit("Female");
            var heavy = Outfit("Male");
            Shape(heavy, "BodyHeavy", 1f);
            var slim = Outfit("Female");
            Shape(slim, "BodyEmaciated", 1f);
            var muscle = Outfit("Male");
            Shape(muscle, "BodyBodybuilderSize", .9f);
            Shape(muscle, "BodyBodybuilderDetails", .48f);
            var curves = Outfit("Female");
            Shape(curves, "BodySuperBreast", 1f);    // the creator's own cap (CreatorCatalog chest size max 1 since female_body.py)
            Shape(curves, "BodyBigHips", .8f);
            Shape(curves, "BodyNarrowWaist", .3f);
            var rows = new[] { male, female, heavy, slim, muscle, curves };
            var sheet = new PreviewSheet(cam, path, 3, rows.Length*3, 390, 455);
            foreach (var r in rows)
            {
                var go = PreviewSheet.Spawn(scene, r, hair, 270f);
                go.GetComponent<GarmentPose>()?.SamplePose();
                foreach (float angle in new[] { 0f, 90f, 180f }) Shot(sheet, go, angle);
                Object.DestroyImmediate(go);
            }
            sheet.Save();
        }

        public static void Profiles(Scene scene, Camera cam, HairLibrary hair, string path)
        {
            var library = AssetDatabase.LoadAssetAtPath<ClothingLibrary>(ArtLibraries.ClothingLibraryPath);
            var profiles = ClothingLibrary.FitProfiles.Where(f =>
                library.Find(Tee).HasFit("Male", f) && library.Find(Shorts).HasFit("Male", f) &&
                library.Find(Tee).HasFit("Female", f) && library.Find(Shorts).HasFit("Female", f)).ToArray();
            if (profiles.Length < 2) return;
            var sheet = new PreviewSheet(cam, path, profiles.Length, profiles.Length*2, 350, 475);
            foreach (string body in new[] { "Male", "Female" })
                foreach (string profile in profiles)
                {
                    var go = PreviewSheet.Spawn(scene, Outfit(body, profile), hair, 270f);
                    go.GetComponent<GarmentPose>()?.SamplePose();
                    Shot(sheet, go, 19f);
                    Object.DestroyImmediate(go);
                }
            sheet.Save();
        }

        // Original gait and seating fixtures for deformation review. These are
        // sampled as bone animation clips on the same rig the creator uses.
        static readonly float[] Neutral = { 8,8,0,0,5,5 };
        internal static readonly float[][] Walk = {
            new float[] { 32,-15,-16,32,16,31 }, new float[] { 8,8,4,8,22,35 },
            new float[] { -15,32,32,-16,31,16 }, new float[] { 8,8,8,4,35,22 },
            new float[] { 32,-15,-16,32,16,31 },
        };
        internal static readonly float[][] Run = {
            new float[] { 50,-30,-25,55,89,25 }, new float[] { 8,8,13,15,30,71 },
            new float[] { -30,50,55,-25,25,89 }, new float[] { 8,8,15,13,71,30 },
            new float[] { 50,-30,-25,55,89,25 },
        };
        internal static readonly float[][] Sit = {
            Neutral, new float[] { 22,22,40,40,47,47,-2,10 },
            new float[] { 25,25,63,63,75,75,-6,15 }, new float[] { 23,23,81,81,98,98,-9,16 },
        };
        internal static readonly float[][] Crouch = {
            Neutral, new float[] { 32,32,49,49,75,75,-3,22 },
            new float[] { 40,40,91,91,130,130,-7,34 },
        };
        static readonly (HumanBodyBones start, HumanBodyBones end)[] Joints = {
            (HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm),
            (HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand),
            (HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm),
            (HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand),
            (HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg),
            (HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot),
            (HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg),
            (HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot),
        };

        internal static void Pose(Animator anim, float[] angles)
        {
            float pelvis = angles.Length > 6 ? angles[6] : 0f;
            float lumbar = angles.Length > 6 ? angles[7] : 0f;
            var hipFrame = Quaternion.AngleAxis(pelvis, Vector3.right);
            var torsoFrame = Quaternion.AngleAxis(pelvis + lumbar, Vector3.right);
            var leftFoot = anim.GetBoneTransform(HumanBodyBones.LeftFoot);
            var rightFoot = anim.GetBoneTransform(HumanBodyBones.RightFoot);
            var leftSole = leftFoot.rotation;
            var rightSole = rightFoot.rotation;
            void Tilt(HumanBodyBones bone, float angle)
            {
                var target = anim.GetBoneTransform(bone);
                target.rotation = Quaternion.AngleAxis(angle, anim.transform.right) * target.rotation;
            }
            if (angles.Length > 6)
            {
                Tilt(HumanBodyBones.Hips, pelvis);
                Tilt(HumanBodyBones.Spine, .69f * lumbar);
                Tilt(HumanBodyBones.Chest, .31f * lumbar);
            }
            void Aim(int index, Quaternion frame, Vector3 target)
            {
                var link = Joints[index];
                var start = anim.GetBoneTransform(link.start);
                var end = anim.GetBoneTransform(link.end);
                start.rotation = Quaternion.FromToRotation(end.position-start.position,
                    anim.transform.TransformDirection(frame * target.normalized)) * start.rotation;
            }
            for (int i = 0; i < 2; i++)
            {
                float side = i == 0 ? -1f : 1f;
                float a = angles[i]*Mathf.Deg2Rad, thigh = angles[i+2]*Mathf.Deg2Rad;
                float ankle = thigh - angles[i+4]*Mathf.Deg2Rad;
                float down = 72f*Mathf.Deg2Rad;
                float elbow = a + (angles.Length > 6 ? 27f : Mathf.Abs(angles[i]) < 16f ? 12f : 54f)*Mathf.Deg2Rad;
                Aim(2*i, torsoFrame, new Vector3(side*Mathf.Cos(down), -Mathf.Cos(a)*Mathf.Sin(down), Mathf.Sin(a)*Mathf.Sin(down)));
                Aim(2*i+1, torsoFrame, new Vector3(.84f*side*Mathf.Cos(down), -Mathf.Cos(elbow)*Mathf.Sin(down), Mathf.Sin(elbow)*Mathf.Sin(down)));
                float spread = angles.Length > 6 ? .065f : .045f;
                Aim(4+2*i, hipFrame, new Vector3(side*spread, -Mathf.Cos(thigh), Mathf.Sin(thigh)));
                Aim(5+2*i, hipFrame, new Vector3(side*.034f, -Mathf.Cos(ankle), Mathf.Sin(ankle)));
            }
            if (angles.Length > 6)
            {
                leftFoot.rotation = leftSole;
                rightFoot.rotation = rightSole;
            }
        }

        static AnimationClip MakeClip(GameObject go, float[][] frames)
        {
            var anim = go.GetComponent<Animator>();
            var transforms = Joints.Select(j => j.start)
                .Concat(new[] { HumanBodyBones.Hips, HumanBodyBones.Spine, HumanBodyBones.Chest,
                                HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot })
                .Select(bone => anim.GetBoneTransform(bone)).ToArray();
            var curves = transforms.Select(b => new[] { new AnimationCurve(), new AnimationCurve(), new AnimationCurve(), new AnimationCurve() }).ToArray();
            // Each key is built from the same starting pose so twist does not accumulate.
            var originals = transforms.Select(b => b.localRotation).ToArray();
            for (int i = 0; i < frames.Length; i++)
            {
                for (int j = 0; j < transforms.Length; j++) transforms[j].localRotation = originals[j];
                Pose(anim, frames[i]);
                for (int j = 0; j < transforms.Length; j++)
                    for (int channel = 0; channel < 4; channel++)
                        curves[j][channel].AddKey((float)i/(frames.Length-1), transforms[j].localRotation[channel]);
            }
            var clip = new AnimationClip { name = "Garment deformation QA", legacy = true };
            for (int j = 0; j < transforms.Length; j++)
                for (int channel = 0; channel < 4; channel++)
                {
                    string path = AnimationUtility.CalculateTransformPath(transforms[j], go.transform);
                    var binding = EditorCurveBinding.FloatCurve(path, typeof(Transform), "m_LocalRotation." + "xyzw"[channel]);
                    AnimationUtility.SetEditorCurve(clip, binding, curves[j][channel]);
                }
            clip.EnsureQuaternionContinuity();
            return clip;
        }

        static void RaiseArm(Animator anim, int side, float amount = 1f)
        {
            float across = side == 0 ? -1f : 1f;
            void Aim(int index, Vector3 direction)
            {
                var joint = Joints[index];
                var start = anim.GetBoneTransform(joint.start);
                var end = anim.GetBoneTransform(joint.end);
                var raised = Quaternion.FromToRotation(end.position - start.position,
                    anim.transform.TransformDirection(direction)) * start.rotation;
                start.rotation = Quaternion.Slerp(start.rotation, raised, amount);
            }
            Aim(2 * side, new Vector3(across * .85f, .50f, .16f));
            Aim(2 * side + 1, new Vector3(across * .58f, .75f, .31f));
        }

        static void PlantFeet(GameObject character)
        {
            var parts = character.GetComponent<CharacterParts>();
            foreach (var shoe in parts.Get(CharacterOutfit.PartSlot(ClothingSlot.Footwear)))
            {
                // The imported bounds enclose the shoes in the bind pose.
                // A tucked foot can move well above that box during the shot.
                shoe.updateWhenOffscreen = true;
                var bounds = shoe.localBounds;
                bounds.Expand(1.15f);
                shoe.localBounds = bounds;
            }
            var shoes = GarmentLayerCheck.PosedMesh(character, ClothingSlot.Footwear).points;
            character.transform.position -= Vector3.up * shoes.Min(p => p.y);
        }

        static GameObject Seat(GameObject character, Material material)
        {
            PlantFeet(character);
            var hips = PreviewSheet.Bone(character, HumanBodyBones.Hips);
            var posed = GarmentLayerCheck.PosedMesh(character, ClothingSlot.Bottom).points;
            var seatPanel = posed.Select(character.transform.TransformPoint)
                .Where(p => p.z < hips.z + .18f && p.y < hips.y - .04f).ToArray();
            float seatY = seatPanel.Min(p => p.y) - .001f;
            Debug.Log($"[SlopCreator] seat contact at {seatY:F3} m, {seatPanel.Count(p => p.y < seatY + .006f)} lower-panel vertices within 6 mm");
            var bench = new GameObject("Seated fit review bench");
            float width = Mathf.Max(.53f, 2f * seatPanel.Max(p => Mathf.Abs(p.x - hips.x)) + .055f);

            void Box(string name, Vector3 position, Vector3 size)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = name;
                go.transform.SetParent(bench.transform, false);
                go.transform.position = position;
                go.transform.localScale = size;
                go.GetComponent<MeshRenderer>().sharedMaterial = material;
            }

            float center = hips.z - .036f;
            Box("Seat", new Vector3(hips.x, seatY - .024f, center), new Vector3(width, .048f, .43f));
            foreach (float side in new[] { -1f, 1f })
                foreach (float end in new[] { -.16f, .16f })
                    Box("Leg", new Vector3(hips.x + side*(width*.5f-.044f), (seatY-.048f)*.5f, center+end),
                        new Vector3(.034f, seatY-.048f, .034f));
            return bench;
        }

        static Material BenchMaterial()
        {
            var surface = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            surface.SetColor("_BaseColor", new Color(.29f, .22f, .17f));
            surface.SetFloat("_Smoothness", .23f);
            return surface;
        }

        public static void Motion(Scene scene, Camera cam, HairLibrary hair, string path)
        {
            var sheet = new PreviewSheet(cam, path, 3, 24, 405, 430);
            var seatMaterial = BenchMaterial();
            void Sample(CharacterRecipe outfit, float[][] frames)
            {
                var go = PreviewSheet.Spawn(scene, outfit, hair, 270f);
                var clip = MakeClip(go, frames);
                bool seated = frames == Sit;
                clip.SampleAnimation(go, seated ? 1f : 0f);
                var fitting = go.GetComponent<GarmentPose>();
                fitting?.SetSeatSupport(seated ? 1f : 0f);
                var bench = seated ? Seat(go, seatMaterial) : null;
                foreach (float angle in new[] { 24f, 92f, 163f }) Shot(sheet, go, angle, seated ? 1.10f : 1.13f);
                if (bench != null) Object.DestroyImmediate(bench);
                Object.DestroyImmediate(clip);
                Object.DestroyImmediate(go);
            }
            foreach (string body in new[] { "Male", "Female" })
                foreach (var keyframes in new[] { Walk, Run, Sit })
                    Sample(Outfit(body), keyframes);
            var heavy = Outfit("Male");
            Shape(heavy, "BodyHeavy", 1f);
            Sample(heavy, Sit);
            var athletic = Outfit("Female");
            Shape(athletic, "BodyBodybuilderSize", .9f);
            Shape(athletic, "BodyBodybuilderDetails", .48f);
            Sample(athletic, Run);
            sheet.Save();
            Object.DestroyImmediate(seatMaterial);
        }

        public static void Construction(Scene scene, Camera cam, HairLibrary hair, string path)
        {
            var sheet = new PreviewSheet(cam, path, 3, 36, 408, 455);
            var details = new PreviewSheet(cam, System.IO.Path.Combine(System.IO.Path.GetDirectoryName(path),
                "unity_garment_construction_details.png"), 3, 6, 450, 330);
            var floor = scene.GetRootGameObjects().FirstOrDefault(go => go.name == "Floor");
            var oldFloor = floor != null ? floor.transform.position : Vector3.zero;
            if (floor != null) floor.transform.position = new Vector3(270f, 0f, 0f);
            var seatMaterial = BenchMaterial();
            var samples = new[] { ("standing", (float[][])null), ("sitting", Sit), ("crouching", Crouch),
                ("walking", Walk), ("running", Run), ("raised arms", null) };
            foreach (string body in new[] { "Male", "Female" })
            foreach (var (label, frames) in samples)
            {
                var go = PreviewSheet.Spawn(scene, Outfit(body, "regular"), hair, 270f);
                bool seated = frames == Sit;
                if (frames != null)
                {
                    var clip = MakeClip(go, frames);
                    clip.SampleAnimation(go, seated || frames == Crouch ? 1f : 0f);
                    Object.DestroyImmediate(clip);
                }
                else if (label == "raised arms")
                {
                    var anim = go.GetComponent<Animator>();
                    RaiseArm(anim, 0);
                    RaiseArm(anim, 1);
                }
                go.GetComponent<GarmentPose>()?.SetSeatSupport(seated ? 1f : 0f);
                var bench = seated ? Seat(go, seatMaterial) : null;
                if (!seated) PlantFeet(go);
                var (tee, shorts) = GarmentLayerCheck.SkinCrossings(go);
                Debug.Log($"[SlopCreator] construction {body} {label}: {tee} tee/skin, {shorts} shorts/skin, {GarmentLayerCheck.Crossings(go)} garment pairs");
                foreach (float angle in new[] { 0f, 90f, 180f })
                    Shot(sheet, go, angle, label == "raised arms" ? 1.30f : 1.13f);
                if (label == "standing")
                {
                    var chest = PreviewSheet.Bone(go, HumanBodyBones.UpperChest);
                    var hips = PreviewSheet.Bone(go, HumanBodyBones.Hips);
                    details.Add(chest + Vector3.up * .073f, new Vector3(.31f, .22f, .84f), 29f);
                    details.Add(chest + Vector3.up * .025f, new Vector3(.68f, .095f, -.38f), 31f);
                    details.Add(hips + Vector3.down * .073f, new Vector3(.25f, .07f, 1.02f), 33f);
                }
                if (bench != null) Object.DestroyImmediate(bench);
                Object.DestroyImmediate(go);
            }
            sheet.Save();
            details.Save();
            if (floor != null) floor.transform.position = oldFloor;
            Object.DestroyImmediate(seatMaterial);
        }

        public static void ConstructionWaistbands(Scene scene, Camera cam, HairLibrary hair, string path)
        {
            var sheet = new PreviewSheet(cam, path, 3, 6, 450, 380);
            foreach (string body in new[] { "Male", "Female" })
            {
                var recipe = Outfit(body, "regular");
                recipe.outfit.RemoveAll(piece => piece.id == Tee);
                var go = PreviewSheet.Spawn(scene, recipe, hair, 270f);
                var hips = PreviewSheet.Bone(go, HumanBodyBones.Hips);
                foreach (float angle in new[] { 12f, 75f, 165f })
                    sheet.Add(hips + Vector3.down * .067f,
                        Quaternion.Euler(0f, angle, 0f) * new Vector3(0f, .15f, .99f), 31f);
                Object.DestroyImmediate(go);
            }
            sheet.Save();
        }

        public static void PanelDetails(Scene scene, Camera cam, HairLibrary hair, string path)
        {
            var sheet = new PreviewSheet(cam, path, 4, 24, 485, 340);
            foreach (string body in new[] { "Male", "Female" })
            foreach (string pose in new[] { "standing", "sitting", "raised arms" })
            {
                var go = PreviewSheet.Spawn(scene, Outfit(body, "regular"), hair, 270f);
                var anim = go.GetComponent<Animator>();
                if (pose == "sitting") Pose(anim, Sit[3]);
                if (pose == "raised arms") { RaiseArm(anim, 0); RaiseArm(anim, 1); }
                go.GetComponent<GarmentPose>()?.SetSeatSupport(pose == "sitting" ? 1f : 0f);
                var chest = PreviewSheet.Bone(go, HumanBodyBones.UpperChest);
                var hips = PreviewSheet.Bone(go, HumanBodyBones.Hips);
                sheet.Add(chest + Vector3.up*.034f, new Vector3(.42f,.11f,.79f), 30f);
                sheet.Add(chest + Vector3.up*.010f, new Vector3(.72f,.07f,-.49f), 30f);
                sheet.Add(hips + new Vector3(0f,-.119f,.10f), new Vector3(.32f,.07f,.94f), 33f);
                sheet.Add(hips + new Vector3(0f,-.110f,.08f), new Vector3(-.53f,.12f,-.83f), 34f);
                Object.DestroyImmediate(go);
            }
            sheet.Save();
        }

        public static void Transitions(Scene scene, Camera cam, HairLibrary hair, string directory, string clips = null)
        {
            const int frames = 16;
            System.IO.Directory.CreateDirectory(directory);
            var selected = clips?.Split(',');
            var metrics = new System.Text.StringBuilder("body,transition,frame,garment_pairs,tee_edge_step,shorts_edge_step\n");
            foreach (string body in new[] { "Male", "Female" })
            foreach (var (name, keys) in new[] { ("walk", Walk), ("run", Run), ("sit", Sit), ("crouch", Crouch), ("raise", (float[][])null) })
            {
                if (selected != null && !selected.Contains(name)) continue;
                var go = PreviewSheet.Spawn(scene, Outfit(body, "regular"), hair, 270f);
                var anim = go.GetComponent<Animator>();
                var garment = go.GetComponent<GarmentPose>();
                var clip = keys == null ? null : MakeClip(go, keys);
                var previousTop = GarmentLayerCheck.PosedMesh(go, ClothingSlot.Top);
                var previousBottom = GarmentLayerCheck.PosedMesh(go, ClothingSlot.Bottom);
                var take = System.IO.Path.Combine(directory, $"{body}_{name}");
                System.IO.Directory.CreateDirectory(take);
                for (int i = 0; i < frames; i++)
                {
                    float fraction = i/(frames-1f);
                    float phase = name == "walk" || name == "run" ? fraction : 1f - Mathf.Abs(2f*fraction-1f);
                    go.transform.position = new Vector3(270f, 0f, 0f);
                    if (clip != null) clip.SampleAnimation(go, phase);
                    else
                    {
                        CreatorPose.Relax(go);
                        float raise = Mathf.SmoothStep(0f, 1f, phase);
                        RaiseArm(anim, 0, raise);
                        RaiseArm(anim, 1, raise);
                    }
                    garment?.SetSeatSupport(name == "sit" ? Mathf.InverseLerp(.69f, .98f, phase) : 0f);
                    var top = GarmentLayerCheck.PosedMesh(go, ClothingSlot.Top);
                    var bottom = GarmentLayerCheck.PosedMesh(go, ClothingSlot.Bottom);
                    float topStep = i == 0 ? 0f : GarmentLayerCheck.EdgeStrain(previousTop, top.points);
                    float bottomStep = i == 0 ? 0f : GarmentLayerCheck.EdgeStrain(previousBottom, bottom.points);
                    metrics.AppendLine(System.FormattableString.Invariant($"{body},{name},{i},{GarmentLayerCheck.Crossings(top, bottom)},{topStep:F4},{bottomStep:F4}"));
                    previousTop = top;
                    previousBottom = bottom;
                    PlantFeet(go);
                    var hips = PreviewSheet.Bone(go, HumanBodyBones.Hips);
                    var aim = hips + new Vector3(0f, .14f, 0f);
                    cam.fieldOfView = 31f;
                    cam.transform.position = aim + new Vector3(1.52f,.050f,2.31f);
                    cam.transform.LookAt(aim);
                    CharacterPipeline.Snap(cam, 392, 392, System.IO.Path.Combine(take, $"{i:000}.png"));
                }
                if (clip != null) Object.DestroyImmediate(clip);
                Object.DestroyImmediate(go);
            }
            System.IO.File.WriteAllText(System.IO.Path.Combine(directory, "transition_checks.csv"), metrics.ToString());
        }

        public static void SleeveShadows(Scene scene, Camera cam, HairLibrary hair, string path)
        {
            var sheet = new PreviewSheet(cam, path, 3, 6, 410, 345);
            var go = PreviewSheet.Spawn(scene, Outfit("Male", "regular"), hair, 270f);
            var anim = go.GetComponent<Animator>();
            RaiseArm(anim, 0);
            RaiseArm(anim, 1);
            go.GetComponent<GarmentPose>()?.SamplePose();
            var body = BodyBind.BodyRenderer(go);
            var tee = go.GetComponent<CharacterParts>().Get(CharacterOutfit.PartSlot(ClothingSlot.Top)).Single();
            var skinShadow = body.shadowCastingMode;
            var clothShadow = tee.shadowCastingMode;
            var key = RenderSettings.sun;
            var keyShadow = key.shadows;
            var chest = PreviewSheet.Bone(go, HumanBodyBones.UpperChest);
            void Shot() => sheet.Add(chest + Vector3.up*.010f, new Vector3(.72f,.07f,-.49f), 30f);
            Shot();
            body.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Shot();
            body.shadowCastingMode = skinShadow;
            tee.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Shot();
            tee.shadowCastingMode = clothShadow;
            key.shadows = LightShadows.None;
            Shot();
            key.shadows = keyShadow;
            var properties = new MaterialPropertyBlock();
            tee.GetPropertyBlock(properties, 0);
            properties.SetFloat("_FoldAOStrength", 0f);
            tee.SetPropertyBlock(properties, 0);
            Shot();
            properties.SetFloat("_SeamStrength", 0f);
            tee.SetPropertyBlock(properties, 0);
            Shot();
            Object.DestroyImmediate(go);
            sheet.Save();
        }

        public static void RunArmProbe(Scene scene, Camera cam, HairLibrary hair, string path)
        {
            var sheet = new PreviewSheet(cam, path, 4, 8, 420, 350);
            var go = PreviewSheet.Spawn(scene, Outfit("Male", "regular"), hair, 270f);
            var clip = MakeClip(go, Run);
            var blend = go.GetComponent<CharacterBlendshapes>();
            foreach (int phase in new[] { 0, 1 })
            {
                clip.SampleAnimation(go, phase*.5f);
                var chest = PreviewSheet.Bone(go, HumanBodyBones.UpperChest);
                foreach (var (name, retreat, drop) in new[] { ("both", 1f, 1f), ("retreat only", 1f, 0f), ("half retreat", .5f, 0f), ("skin only", 0f, 0f) })
                {
                    go.GetComponent<GarmentPose>()?.SamplePose();
                    var side = phase == 0 ? "R" : "L";
                    string back = $"ClothPoseArm{side}Back", dropped = $"ClothPoseArm{side}Dropped";
                    float backWeight = blend.Get(back), droppedWeight = blend.Get(dropped);
                    blend.Set(back, retreat*backWeight);
                    blend.Set(dropped, drop*droppedWeight);
                    var (skin, _) = GarmentLayerCheck.SkinCrossings(go);
                    Debug.Log($"[SlopCreator] running sleeve {side} {name}: {skin} skin pairs, back weight {backWeight:F2}, drop weight {droppedWeight:F2}");
                    sheet.Add(chest+Vector3.up*.04f, new Vector3(phase == 0 ? .98f : -.98f,.10f,-.74f), 28f);
                }
            }
            Object.DestroyImmediate(clip);
            Object.DestroyImmediate(go);
            sheet.Save();
        }

        public static void Layering(Scene scene, Camera cam, HairLibrary hair, string path)
        {
            var sheet = new PreviewSheet(cam, path, 3, 12, 405, 430);
            var seatMaterial = BenchMaterial();
            var floor = scene.GetRootGameObjects().FirstOrDefault(go => go.name == "Floor");
            var oldFloor = floor != null ? floor.transform.position : Vector3.zero;
            if (floor != null) floor.transform.position = new Vector3(270f, 0f, 0f);

            void Row(string label, CharacterRecipe outfit)
            {
                var go = PreviewSheet.Spawn(scene, outfit, hair, 270f);
                var clip = MakeClip(go, Sit);
                clip.SampleAnimation(go, 1f);
                var garmentPose = go.GetComponent<GarmentPose>();
                garmentPose?.SetSeatSupport(1f);
                var shapes = go.GetComponent<CharacterBlendshapes>();
                foreach (string key in new[] { GarmentPose.LayerWaist, GarmentPose.LayerWaistHeavy,
                                               GarmentPose.LayerSeat, GarmentPose.LayerSeatHeavy, GarmentPose.LayerSeatCurve })
                    shapes.Set(key, 0f);
                int without = GarmentLayerCheck.Crossings(go);
                garmentPose?.SamplePose();
                int corrected = GarmentLayerCheck.Crossings(go);
                Debug.Log($"[SlopCreator] layers {label}: {without} -> {corrected} crossing triangle pairs on the animated rig");
                var bench = Seat(go, seatMaterial);
                foreach (float angle in new[] { 24f, 92f, 163f })
                    Shot(sheet, go, angle, 1.10f);
                Object.DestroyImmediate(bench);
                Object.DestroyImmediate(clip);
                Object.DestroyImmediate(go);
            }

            var heavyMan = Outfit("Male");
            Shape(heavyMan, "BodyHeavy", 1f);
            Row("male heavy seated", heavyMan);
            var heavyWoman = Outfit("Female");
            Shape(heavyWoman, "BodyHeavy", 1f);
            Row("female heavy seated", heavyWoman);
            var mixedCuts = Outfit("Male", "fitted");
            mixedCuts.outfit.Find(o => o.id == Shorts).fit = "oversized";
            Row("fitted tee with oversized shorts seated", mixedCuts);
            var curvy = Outfit("Female", "regular");
            curvy.outfit.Find(o => o.id == Shorts).fit = "baggy";
            Shape(curvy, "BodyBigHips", .6f);
            Shape(curvy, "BodyAssLarge", .5f);
            Row("wide hips with baggy shorts seated", curvy);
            sheet.Save();
            if (floor != null) floor.transform.position = oldFloor;
            Object.DestroyImmediate(seatMaterial);
        }

        public static void Deformation(Scene scene, Camera cam, HairLibrary hair, string path)
        {
            var sheet = new PreviewSheet(cam, path, 3, 18, 375, 420);
            var floor = scene.GetRootGameObjects().FirstOrDefault(go => go.name == "Floor");
            var oldFloor = floor != null ? floor.transform.position : Vector3.zero;
            if (floor != null) floor.transform.position = new Vector3(270f, 0f, 0f);
            var material = BenchMaterial();
            foreach (string body in new[] { "Male", "Female" })
            {
                var go = PreviewSheet.Spawn(scene, Outfit(body, "regular"), hair, 270f);
                var garment = go.GetComponent<GarmentPose>();
                var anim = go.GetComponent<Animator>();
                float Drop(HumanBodyBones upper, HumanBodyBones lower)
                {
                    var direction = (anim.GetBoneTransform(lower).position - anim.GetBoneTransform(upper).position).normalized;
                    return Mathf.Asin(Mathf.Clamp01(Mathf.Sqrt(direction.y * direction.y + direction.z * direction.z))) * Mathf.Rad2Deg;
                }
                Debug.Log($"[SlopCreator] {body} creator sleeve angles {Drop(HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm):F1}/{Drop(HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm):F1}");
                var tee = GarmentLayerCheck.PosedMesh(go, ClothingSlot.Top);
                var shorts = GarmentLayerCheck.PosedMesh(go, ClothingSlot.Bottom);
                foreach (var frames in new[] { null, Sit, Crouch })
                {
                    CreatorPose.Relax(go);
                    go.transform.position = new Vector3(270f, 0f, 0f);
                    if (frames != null)
                    {
                        var clip = MakeClip(go, frames);
                        clip.SampleAnimation(go, 1f);
                        Object.DestroyImmediate(clip);
                    }
                    bool onSeat = frames == Sit;
                    garment?.SetSeatSupport(onSeat ? 1f : 0f);
                    var stool = onSeat ? Seat(go, material) : null;
                    if (!onSeat) PlantFeet(go);
                    string pose = onSeat ? "seated" : frames == Crouch ? "crouched" : "standing";
                    float top = GarmentLayerCheck.EdgeStrain(tee, GarmentLayerCheck.PosedMesh(go, ClothingSlot.Top).points);
                    float bottom = GarmentLayerCheck.EdgeStrain(shorts, GarmentLayerCheck.PosedMesh(go, ClothingSlot.Bottom).points);
                    Debug.Log($"[SlopCreator] deformation {body} {pose}: tee {top:P1}, shorts {bottom:P1} at 95th-percentile edge strain, {GarmentLayerCheck.Crossings(go)} garment crossings");
                    var (teeSkin, shortSkin) = GarmentLayerCheck.SkinCrossings(go);
                    Debug.Log($"[SlopCreator] visible skin contacts {body} {pose}: {teeSkin} tee, {shortSkin} shorts crossing pairs from bind-pose zones");
                    float aim = onSeat ? 1.10f : frames == Crouch ? 1.15f : .94f;
                    float distance = frames == null ? 3.95f : 3.22f;
                    foreach (float angle in new[] { 0f, 90f, 180f })
                    {
                        var view = Quaternion.Euler(0f, angle, 0f) * new Vector3(0f, .035f, distance);
                        var hips = PreviewSheet.Bone(go, HumanBodyBones.Hips);
                        sheet.Add(new Vector3(hips.x, hips.y + aim - 1f, hips.z + .10f), view, 28f);
                    }
                    if (stool != null) Object.DestroyImmediate(stool);
                }
                Object.DestroyImmediate(go);
            }
            sheet.Save();
            if (floor != null) floor.transform.position = oldFloor;
            Object.DestroyImmediate(material);
        }

        [System.Serializable]
        sealed class GarmentFixture
        {
            public string[] bones;
            public FixturePose[] poses;
        }

        [System.Serializable]
        sealed class FixturePose
        {
            public string name;
            public float[] matrices;
        }

        public static void ExportFixtures(Scene scene, HairLibrary hair, string directory)
        {
            foreach (string body in new[] { "Male", "Female" })
            {
                var go = PreviewSheet.Spawn(scene, Outfit(body, "regular"), hair, 0f);
                try
                {
                    var skin = BodyBind.BodyRenderer(go);
                    var bones = skin.bones;
                    var binds = skin.sharedMesh.bindposes;
                    var frame = BodyBind.Of(skin).meshToBody.inverse;
                    FixturePose Capture(string name)
                    {
                        var pose = new FixturePose { name = name, matrices = new float[bones.Length * 16] };
                        for (int i = 0; i < bones.Length; i++)
                        {
                            var m = go.transform.worldToLocalMatrix * bones[i].localToWorldMatrix * binds[i] * frame;
                            for (int j = 0; j < 16; j++) pose.matrices[i * 16 + j] = m[j / 4, j % 4];
                        }
                        return pose;
                    }
                    var poses = new System.Collections.Generic.List<FixturePose> { Capture("creator_relaxed") };
                    var anim = go.GetComponent<Animator>();
                    foreach (var (suffix, pitch) in new[] { ("Forward", 50f), ("ForwardMid", 32f), ("Back", -30f), ("BackMid", -15f) })
                    {
                        for (int side = 0; side < 2; side++)
                        {
                            CreatorPose.Relax(go);
                            var angles = (float[])Neutral.Clone();
                            angles[side] = pitch;
                            Pose(anim, angles);
                            poses.Add(Capture($"ClothPoseArm{(side == 0 ? "L" : "R")}{suffix}"));
                        }
                    }
                    foreach (var (name, angles) in new[] {
                        ("sit_entry", Sit[1]), ("sit_mid", Sit[2]), ("sit", Sit[3]),
                        ("crouch_entry", Crouch[1]), ("crouch", Crouch[2]),
                    })
                    {
                        CreatorPose.Relax(go);
                        Pose(anim, angles);
                        poses.Add(Capture(name));
                    }
                    foreach (var (name, keys, phase) in new[] {
                        ("sit_transition", Sit, .8f), ("crouch_transition", Crouch, 2f/3f),
                    })
                    {
                        CreatorPose.Relax(go);
                        var clip = MakeClip(go, keys);
                        clip.SampleAnimation(go, phase);
                        poses.Add(Capture(name));
                        Object.DestroyImmediate(clip);
                    }
                    for (int side = 0; side < 2; side++)
                    {
                        CreatorPose.Relax(go);
                        RaiseArm(anim, side);
                        poses.Add(Capture($"ClothPoseArm{(side == 0 ? "L" : "R")}Raised"));
                    }
                    var data = new GarmentFixture { bones = bones.Select(b => b.name).ToArray(), poses = poses.ToArray() };
                    System.IO.File.WriteAllText(System.IO.Path.Combine(directory, $"shoulder_pose_{body}.json"), JsonUtility.ToJson(data));
                }
                finally { Object.DestroyImmediate(go); }
            }
        }

        public static void Shoulders(Scene scene, Camera cam, HairLibrary hair, string path)
        {
            var sheet = new PreviewSheet(cam, path, 3, 24, 370, 345);
            void Row(string label, CharacterRecipe outfit, float[][] frames = null)
            {
                var go = PreviewSheet.Spawn(scene, outfit, hair, 270f);
                if (frames != null)
                {
                    var clip = MakeClip(go, frames);
                    clip.SampleAnimation(go, frames == Sit ? 1f : 0f);
                    Object.DestroyImmediate(clip);
                }
                go.GetComponent<GarmentPose>()?.SetSeatSupport(frames == Sit ? 1f : 0f);
                var (skin, self, cap) = GarmentLayerCheck.Shoulders(go);
                Debug.Log($"[SlopCreator] armholes {outfit.bodyType} {label}: {skin} skin crossings, {self} self crossings, {cap:F1} mm shoulder cap");
                var chest = PreviewSheet.Bone(go, HumanBodyBones.UpperChest);
                foreach (float angle in new[] { 9f, 89f, 163f })
                {
                    var view = Quaternion.Euler(0f, angle, 0f) * new Vector3(0f, .03f, 1.73f);
                    sheet.Add(chest + new Vector3(0f, .04f, 0f), view, 27f);
                }
                Object.DestroyImmediate(go);
            }
            foreach (string body in new[] { "Male", "Female" })
            {
                Row("regular relaxed arms", Outfit(body, "regular"));
                var heavy = Outfit(body, "fitted");
                Shape(heavy, "BodyHeavy", 1f);
                Row("fitted heavy relaxed arms", heavy);
                Row("relaxed seated", Outfit(body), Sit);
                var reach = Outfit(body, "regular");
                Shape(reach, "BodyBodybuilderSize", .85f);
                Row("muscular arm swing", reach, Run);
            }
            sheet.Save();
        }
    }
}
