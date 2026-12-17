using UnityEngine;

namespace Questbound.Gameplay
{
    /// <summary>
    /// Builds the whole village from primitives and runtime materials, so the
    /// project needs no prefabs, models or scene YAML: clone, open any empty
    /// scene, press Play.
    /// </summary>
    public static class WorldBuilder
    {
        public static readonly Vector3 PlayerStart = new Vector3(0f, 0f, -6f);
        public static readonly Vector3 MiraPosition = new Vector3(-5f, 0f, 2f);
        public static readonly Vector3 BramPosition = new Vector3(6f, 0f, 3f);
        public static readonly Vector3 ShrinePosition = new Vector3(9f, 0f, -8f);

        public static readonly Vector3[] PetalPositions =
        {
            new Vector3(7f, 0f, -2f), new Vector3(9f, 0f, 0f), new Vector3(11f, 0f, -3f),
            new Vector3(8f, 0f, 2f), new Vector3(12f, 0f, 1f),
        };

        public static readonly Vector3[] MoonshardPositions =
        {
            new Vector3(7.5f, 0f, -9.5f), new Vector3(10.5f, 0f, -6.5f), new Vector3(11f, 0f, -10f),
        };

        public static readonly Vector3[] WolfSpawnPositions =
        {
            new Vector3(-3f, 0f, 10f), new Vector3(1f, 0f, 12f),
            new Vector3(4f, 0f, 9f), new Vector3(-6f, 0f, 13f),
        };

        public const float WorldHalfExtent = 15f;

        private static Material Mat(float r, float g, float b, float emission = 0f)
        {
            var material = new Material(Shader.Find("Standard")) { color = new Color(r, g, b) };
            if (emission > 0f)
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", new Color(r, g, b) * emission);
            }
            return material;
        }

        private static GameObject Primitive(Transform parent, PrimitiveType type, string name,
            Vector3 position, Vector3 scale, Material material, Vector3 euler = default)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            go.transform.localScale = scale;
            go.transform.eulerAngles = euler;
            go.GetComponent<Renderer>().sharedMaterial = material;
            Object.Destroy(go.GetComponent<Collider>());
            return go;
        }

        public static Camera BuildCameraAndLights(Transform parent)
        {
            var cameraObject = new GameObject("Main Camera");
            cameraObject.transform.SetParent(parent, false);
            cameraObject.tag = "MainCamera";
            var camera = cameraObject.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.55f, 0.75f, 0.9f);
            cameraObject.AddComponent<AudioListener>();

            var lightObject = new GameObject("Sun");
            lightObject.transform.SetParent(parent, false);
            lightObject.transform.eulerAngles = new Vector3(50f, -30f, 0f);
            var light = lightObject.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.1f;
            return camera;
        }

        public static void BuildVillage(Transform parent)
        {
            Material grass = Mat(0.35f, 0.62f, 0.32f);
            Material path = Mat(0.76f, 0.68f, 0.5f);
            Material wall = Mat(0.92f, 0.85f, 0.7f);
            Material roof = Mat(0.65f, 0.3f, 0.22f);
            Material trunk = Mat(0.4f, 0.28f, 0.18f);
            Material leaves = Mat(0.2f, 0.48f, 0.24f);
            Material stone = Mat(0.55f, 0.57f, 0.62f);

            Primitive(parent, PrimitiveType.Cube, "Ground",
                new Vector3(0f, -0.25f, 0f), new Vector3(34f, 0.5f, 34f), grass);
            Primitive(parent, PrimitiveType.Cube, "VillagePath",
                new Vector3(0f, 0.02f, 2f), new Vector3(26f, 0.04f, 2.2f), path);
            Primitive(parent, PrimitiveType.Cube, "NorthRoad",
                new Vector3(0f, 0.02f, 9f), new Vector3(2.2f, 0.04f, 14f), path);

            House(parent, new Vector3(-8f, 0f, 5f), wall, roof);
            House(parent, new Vector3(9f, 0f, 6f), wall, roof);
            House(parent, new Vector3(-11f, 0f, -4f), wall, roof);

            foreach (Vector3 tree in new[]
            {
                new Vector3(-12f, 0f, 8f), new Vector3(-9f, 0f, 11f), new Vector3(6f, 0f, 12f),
                new Vector3(12f, 0f, 8f), new Vector3(-13f, 0f, -9f), new Vector3(13f, 0f, -12f),
                new Vector3(-4f, 0f, -12f), new Vector3(3f, 0f, -13f),
            })
            {
                Primitive(parent, PrimitiveType.Cylinder, "TreeTrunk",
                    tree + Vector3.up * 0.7f, new Vector3(0.35f, 0.7f, 0.35f), trunk);
                Primitive(parent, PrimitiveType.Sphere, "TreeCanopy",
                    tree + Vector3.up * 2f, new Vector3(1.7f, 1.7f, 1.7f), leaves);
            }

            // Shrine: ring of standing stones around a glowing core.
            for (int i = 0; i < 5; i++)
            {
                float angle = i * Mathf.PI * 2f / 5f;
                Vector3 offset = new Vector3(Mathf.Cos(angle) * 1.6f, 0f, Mathf.Sin(angle) * 1.6f);
                Primitive(parent, PrimitiveType.Cube, "ShrineStone",
                    ShrinePosition + offset + Vector3.up * 0.9f,
                    new Vector3(0.5f, 1.8f, 0.5f), stone,
                    new Vector3(0f, -angle * Mathf.Rad2Deg, 4f));
            }
            Primitive(parent, PrimitiveType.Sphere, "ShrineCore",
                ShrinePosition + Vector3.up * 0.8f, new Vector3(0.7f, 0.7f, 0.7f),
                Mat(0.55f, 0.85f, 1f, emission: 1.4f));
        }

        private static void House(Transform parent, Vector3 position, Material wall, Material roof)
        {
            Primitive(parent, PrimitiveType.Cube, "House",
                position + Vector3.up * 1.2f, new Vector3(3.4f, 2.4f, 3f), wall);
            Primitive(parent, PrimitiveType.Cube, "Roof",
                position + Vector3.up * 2.9f, new Vector3(2.7f, 0.35f, 3.5f), roof,
                new Vector3(0f, 0f, 38f));
            Primitive(parent, PrimitiveType.Cube, "Roof",
                position + Vector3.up * 2.9f, new Vector3(2.7f, 0.35f, 3.5f), roof,
                new Vector3(0f, 0f, -38f));
        }

        /// <summary>Simple capsule character with a floating name label.</summary>
        public static GameObject BuildCharacter(Transform parent, string name, Vector3 position,
            Color bodyColor, Color headColor)
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.position = position;
            Primitive(root.transform, PrimitiveType.Capsule, "Body",
                position + Vector3.up * 0.85f, new Vector3(0.7f, 0.85f, 0.7f),
                Mat(bodyColor.r, bodyColor.g, bodyColor.b));
            Primitive(root.transform, PrimitiveType.Sphere, "Head",
                position + Vector3.up * 1.85f, new Vector3(0.55f, 0.55f, 0.55f),
                Mat(headColor.r, headColor.g, headColor.b));

            var labelObject = new GameObject("Label");
            labelObject.transform.SetParent(root.transform, false);
            labelObject.transform.position = position + Vector3.up * 2.5f;
            var label = labelObject.AddComponent<TextMesh>();
            label.text = name;
            label.fontSize = 48;
            label.characterSize = 0.06f;
            label.anchor = TextAnchor.MiddleCenter;
            label.color = Color.white;
            return root;
        }

        public static GameObject BuildPickup(Transform parent, string name, Vector3 position, bool moonshard)
        {
            if (moonshard)
                return Primitive(parent, PrimitiveType.Cube, name,
                    position + Vector3.up * 0.55f, new Vector3(0.32f, 0.85f, 0.32f),
                    Mat(0.55f, 0.9f, 1f, emission: 1.2f), new Vector3(0f, 30f, 18f));
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.position = position;
            Primitive(root.transform, PrimitiveType.Cylinder, "Stem",
                position + Vector3.up * 0.25f, new Vector3(0.08f, 0.25f, 0.08f),
                Mat(0.25f, 0.55f, 0.25f));
            Primitive(root.transform, PrimitiveType.Sphere, "Bloom",
                position + Vector3.up * 0.6f, new Vector3(0.5f, 0.35f, 0.5f),
                Mat(1f, 0.8f, 0.25f, emission: 0.5f));
            return root;
        }

        public static GameObject BuildWolf(Transform parent, Vector3 position)
        {
            var root = new GameObject("Wolf");
            root.transform.SetParent(parent, false);
            root.transform.position = position;
            Material fur = Mat(0.42f, 0.44f, 0.5f);
            Material dark = Mat(0.25f, 0.26f, 0.3f);
            Primitive(root.transform, PrimitiveType.Cube, "Body",
                position + Vector3.up * 0.55f, new Vector3(0.55f, 0.55f, 1.1f), fur);
            Primitive(root.transform, PrimitiveType.Cube, "Head",
                position + new Vector3(0f, 0.8f, 0.75f), new Vector3(0.45f, 0.45f, 0.5f), fur);
            Primitive(root.transform, PrimitiveType.Cube, "Snout",
                position + new Vector3(0f, 0.68f, 1.1f), new Vector3(0.25f, 0.22f, 0.3f), dark);
            Primitive(root.transform, PrimitiveType.Cube, "Tail",
                position + new Vector3(0f, 0.75f, -0.7f), new Vector3(0.16f, 0.16f, 0.55f), dark,
                new Vector3(-30f, 0f, 0f));
            foreach (Vector3 leg in new[]
            {
                new Vector3(-0.18f, 0.2f, 0.4f), new Vector3(0.18f, 0.2f, 0.4f),
                new Vector3(-0.18f, 0.2f, -0.4f), new Vector3(0.18f, 0.2f, -0.4f),
            })
                Primitive(root.transform, PrimitiveType.Cube, "Leg",
                    position + leg, new Vector3(0.16f, 0.4f, 0.16f), dark);
            return root;
        }
    }
}
