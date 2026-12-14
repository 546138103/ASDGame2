using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

[DisallowMultipleComponent]
[RequireComponent(typeof(BatteryDropPanel))]
public sealed class BatteryRain : MonoBehaviour
{
    public const float Duration = 30f;
    public const int MaxCount = 300;

    [SerializeField] private GameObject battery;
    [SerializeField] private Camera displayCamera;
    [SerializeField, Range(0, MaxCount), Tooltip("每轮 30 秒内生成的电池总数，重新开始后生效")]
    private int countPerRound = 30;
    [SerializeField, Tooltip("托盘内侧的宽度和深度，单位为 Unity 世界单位")]
    private Vector2 areaSize = new(14f, 6f);
    [SerializeField, Min(3f), Tooltip("相对于托盘底面的生成高度")]
    private float dropHeight = 6.2f;

    private const float BatteryScale = 0.46f;
    private const float Clearance = 0.91f;
    private readonly List<GameObject> drops = new();
    private readonly List<Material> trayMaterials = new();
    private PhysicsMaterial contact;
    private BatteryDropPanel panel;
    private Vector2 area;
    private float height;
    private double startedAt;
    private float nextDrop;
    private float previousAspect;

    public int Target { get; private set; }
    public int Spawned => drops.Count;
    public int NextCount
    {
        get => countPerRound;
        set => countPerRound = Mathf.Clamp(value, 0, MaxCount);
    }

    private void OnValidate()
    {
        areaSize.x = Mathf.Max(3f, areaSize.x);
        areaSize.y = Mathf.Max(3f, areaSize.y);
        dropHeight = Mathf.Max(3f, dropHeight);
        NextCount = countPerRound;
    }

    private void Start()
    {
        if (battery == null || displayCamera == null)
        {
            Debug.LogError("Battery Rain requires a battery model and camera.", this);
            enabled = false;
            return;
        }

        battery.SetActive(false);
        contact = new PhysicsMaterial("Battery shell")
        {
            dynamicFriction = 0.52f, staticFriction = 0.65f, bounciness = 0.24f,
            bounceCombine = PhysicsMaterialCombine.Maximum
        };
        area = areaSize;
        height = dropHeight;
        BuildTray();
        FrameTray();
        panel = GetComponent<BatteryDropPanel>();
        panel.Initialize(this);
        Restart();
    }

    public void Restart()
    {
        foreach (GameObject item in drops)
        {
            if (item == null) continue;
            item.SetActive(false);
            Destroy(item);
        }
        drops.Clear();
        Target = NextCount;
        startedAt = Time.timeAsDouble;
        nextDrop = 0f;
        Tick(0f);
    }

    private void Update()
    {
        if (Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame)
        {
            Restart();
            return;
        }
        if (!Mathf.Approximately(displayCamera.aspect, previousAspect)) FrameTray();
        Tick(Mathf.Min(Duration, (float)(Time.timeAsDouble - startedAt)));
    }

    private void Tick(float elapsed)
    {
        // Give each battery one time slot. Catch up after a long frame without losing drops.
        while (Spawned < Target && elapsed >= nextDrop)
        {
            Drop();
            nextDrop = (Spawned + Random.Range(0.05f, 0.82f)) * Duration / Target;
        }
        panel.Display(Spawned, Target, Duration - elapsed);
    }

    private void Drop()
    {
        Vector3 position = Vector3.zero;
        // Try a different spot if several batteries are released close together.
        for (int attempt = 0; attempt < 10; attempt++)
        {
            position = transform.position + new Vector3(
                Random.Range(-area.x * 0.5f + Clearance, area.x * 0.5f - Clearance),
                height, Random.Range(-area.y * 0.5f + Clearance, area.y * 0.5f - Clearance));
            if (!Physics.CheckSphere(position, Clearance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) break;
        }

        var rotation = Quaternion.Euler(Random.Range(-28f, 28f), 180f + Random.Range(-50f, 50f), Random.Range(-78f, 78f));
        GameObject item = Instantiate(battery, position, rotation, transform);
        item.name = $"Volt AA {Spawned + 1:000}";
        item.transform.localScale = battery.transform.localScale * BatteryScale;
        var bounds = item.GetComponentInChildren<MeshFilter>(true).sharedMesh.bounds;
        var shape = item.AddComponent<CapsuleCollider>();
        shape.center = bounds.center;
        shape.direction = 1;
        shape.radius = bounds.extents.x;
        shape.height = bounds.size.y;
        shape.sharedMaterial = contact;

        var body = item.AddComponent<Rigidbody>();
        body.mass = 0.024f;
        body.angularDamping = 0.48f;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        item.SetActive(true);
        body.angularVelocity = new Vector3(Random.Range(-1.1f, 1.1f), Random.Range(-0.8f, 0.8f), Random.Range(-2.4f, 2.4f));
        drops.Add(item);
    }

    private void FrameTray()
    {
        previousAspect = displayCamera.aspect;
        displayCamera.orthographic = true;
        displayCamera.clearFlags = CameraClearFlags.SolidColor;
        displayCamera.backgroundColor = new Color32(205, 219, 228, 255);
        const float tilt = 29f;
        float radians = tilt * Mathf.Deg2Rad;
        float vertical = Mathf.Cos(radians) * (height + Clearance + 0.5f) + Mathf.Sin(radians) * (area.y + 0.7f);
        float size = Mathf.Max(vertical / 1.63f, (area.x + 1.6f) / (2f * previousAspect));
        displayCamera.orthographicSize = size;
        Quaternion rotation = Quaternion.Euler(tilt, 0f, 0f);
        Vector3 center = transform.position + Vector3.up * ((height + Clearance - 0.5f) * 0.5f);
        Vector3 cameraPosition = center + rotation * new Vector3(0, size * 0.10f, -Mathf.Max(24f, area.y + height));
        displayCamera.transform.SetPositionAndRotation(cameraPosition, rotation);
    }

    private void BuildTray()
    {
        Material frame = Finish("Frame", new Color32(33, 53, 76, 255));
        Material bed = Finish("Liner", new Color32(139, 170, 182, 255));
        Material trim = Finish("Corner paint", new Color32(255, 143, 38, 255));
        Material rule = Finish("Grid lines", new Color32(119, 151, 165, 255));
        float width = area.x;
        float depth = area.y;
        var tray = new GameObject("Catch tray").transform;
        tray.SetParent(transform, false);

        void Part(string partName, Vector3 center, Vector3 size, Material finish)
        {
            var part = GameObject.CreatePrimitive(PrimitiveType.Cube);
            part.name = partName;
            part.transform.SetParent(tray, false);
            part.transform.localPosition = center;
            part.transform.localScale = size;
            part.GetComponent<BoxCollider>().enabled = false;
            part.GetComponent<Renderer>().sharedMaterial = finish;
        }

        void Barrier(Vector3 center, Vector3 size)
        {
            var wall = tray.gameObject.AddComponent<BoxCollider>();
            wall.center = center;
            wall.size = size;
        }

        Part("Base", new Vector3(0, -0.23f, 0), new Vector3(width + 0.44f, 0.34f, depth + 0.44f), frame);
        Part("Liner", new Vector3(0, -0.04f, 0), new Vector3(width, 0.08f, depth), bed);
        Barrier(new Vector3(0, -0.25f, 0), new Vector3(width + 1, 0.5f, depth + 1));
        for (int i = 1; i < width; i++)
            Part("Grid", new Vector3(i - width * 0.5f, 0, 0), new Vector3(0.017f, 0.002f, depth), rule);
        for (int i = 1; i < depth; i++)
            Part("Grid", new Vector3(0, 0, i - depth * 0.5f), new Vector3(width, 0.002f, 0.017f), rule);

        float wallHeight = height + 3f;
        foreach (int side in new[] { -1, 1 })
        {
            float x = (width * 0.5f + 0.11f) * side;
            float z = (depth * 0.5f + 0.11f) * side;
            Part("Side rail", new Vector3(x, 0.1f, 0), new Vector3(0.22f, 0.34f, depth), frame);
            Part("End rail", new Vector3(0, 0.1f, z), new Vector3(width + 0.44f, 0.34f, 0.22f), frame);
            Barrier(new Vector3(x, wallHeight * 0.5f, 0), new Vector3(0.22f, wallHeight, depth + 0.44f));
            Barrier(new Vector3(0, wallHeight * 0.5f, z), new Vector3(width + 0.44f, wallHeight, 0.22f));
            foreach (int end in new[] { -1, 1 })
            {
                Part("Corner", new Vector3((width * 0.5f - 0.22f) * end, 0.275f, z),
                    new Vector3(0.88f, 0.018f, 0.22f), trim);
            }
        }
    }

    private Material Finish(string label, Color color)
    {
        var material = new Material(battery.GetComponentInChildren<Renderer>(true).sharedMaterial)
        {
            name = label, color = color
        };
        material.SetFloat("_Smoothness", 0.22f);
        material.SetFloat("_Metallic", 0f);
        trayMaterials.Add(material);
        return material;
    }

    private void OnDestroy()
    {
        foreach (Material material in trayMaterials) Destroy(material);
        if (contact != null) Destroy(contact);
    }
}
