using UnityEngine;

/// <summary>
/// Flashing emergency lights (police, ambulance...).
///
/// Put it on the vehicle prefab's root. For each light, add an entry to Lights:
///  - Point: an empty object you place on the roof where the light is
///    (right-click the vehicle > Create Empty, then move it onto the light).
///    OR the siren part itself, if it's a separate object in the model.
///  - Color: red, blue...
///  - Group: lights in group A and group B take turns, like real sirens.
///
/// If Point is an empty, a glowing light is added there. If Point is the
/// model's own siren part, that part itself flashes.
/// Each group can also cast a real coloured light onto the car and the road.
/// </summary>
public class SirenFlasher : MonoBehaviour
{
    public enum Group { A, B }

    [System.Serializable]
    public class SirenLight
    {
        public Transform point;
        public Color color = Color.red;
        public Group group = Group.A;
        [Tooltip("Size of the glowing light added at an empty Point.")]
        public float size = 0.3f;
    }

    [SerializeField] private SirenLight[] lights;

    [Tooltip("One full flash cycle (seconds). Lower = faster.")]
    [SerializeField] private float cycleTime = 0.8f;

    [Tooltip("Also light up the car and the road around it. Costs a little performance on older phones.")]
    [SerializeField] private bool castRealLight = false;
    [SerializeField] private float lightRange = 4f;
    [SerializeField] private float lightIntensity = 3f;

    private class Runtime
    {
        public SirenLight def;
        public Material[] materials;   // what we flash
        public Light glow;              // optional real light
    }

    private Runtime[] runtime;
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

    private void Start()
    {
        if (lights == null) return;
        runtime = new Runtime[lights.Length];

        for (int i = 0; i < lights.Length; i++)
        {
            SirenLight def = lights[i];
            if (def == null || def.point == null) continue;
            var rt = new Runtime { def = def };

            Renderer existing = def.point.GetComponent<Renderer>();
            if (existing != null)
            {
                rt.materials = existing.materials;          // the model's own siren part (own copies, so the body isn't affected)
            }
            else
            {
                rt.materials = new[] { MakeBulb(def) };      // add a little glowing light at the empty
            }
            foreach (Material m in rt.materials) m.EnableKeyword("_EMISSION");

            if (castRealLight)
            {
                var lightGO = new GameObject("SirenGlow");
                lightGO.transform.SetParent(def.point, false);
                lightGO.transform.localPosition = Vector3.up * 0.3f;
                rt.glow = lightGO.AddComponent<Light>();
                rt.glow.type = LightType.Point;
                rt.glow.color = def.color;
                rt.glow.range = lightRange;
                rt.glow.intensity = 0f;
                rt.glow.shadows = LightShadows.None;
            }
            runtime[i] = rt;
        }
    }

    private Material MakeBulb(SirenLight def)
    {
        var mb = new LowPolyMeshBuilder(1);
        mb.Blob(0, Vector3.zero, new Vector3(1f, 0.6f, 1f) * def.size * 0.5f, 0.05f, new System.Random(1));
        var bulb = new GameObject("SirenBulb");
        bulb.transform.SetParent(def.point, false);
        // "Size" is in normal units, even if the model inside the vehicle is scaled up or down
        // (but it still shrinks with the whole vehicle, e.g. on the home screen stand).
        Vector3 outside = transform.parent != null ? transform.parent.lossyScale : Vector3.one;
        Vector3 s = def.point.lossyScale;
        bulb.transform.localScale = new Vector3(outside.x / Mathf.Max(0.0001f, s.x), outside.y / Mathf.Max(0.0001f, s.y), outside.z / Mathf.Max(0.0001f, s.z));
        bulb.AddComponent<MeshFilter>().sharedMesh = mb.Build("SirenBulb");
        var r = bulb.AddComponent<MeshRenderer>();
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        var m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.8f);
        r.sharedMaterial = m;
        return m;
    }

    private void Update()
    {
        if (runtime == null) return;

        // Pattern: A flashes twice, then B flashes twice.
        float t = Mathf.Repeat(Time.time, cycleTime) / cycleTime;   // 0..1
        bool firstHalf = t < 0.5f;
        float inHalf = Mathf.Repeat(t * 2f, 1f);                     // 0..1 within the half
        bool blink = inHalf < 0.2f || (inHalf > 0.35f && inHalf < 0.55f);
        bool aOn = firstHalf && blink;
        bool bOn = !firstHalf && blink;

        foreach (Runtime rt in runtime)
        {
            if (rt == null) continue;
            bool on = rt.def.group == Group.A ? aOn : bOn;
            Color c = rt.def.color;

            foreach (Material m in rt.materials)
            {
                m.SetColor(BaseColorId, on ? Color.Lerp(c, Color.white, 0.35f) : c * 0.35f);
                m.SetColor(EmissionId, on ? c * 4f : Color.black);   // bright HDR glow (shows as bloom if enabled)
            }
            if (rt.glow != null) rt.glow.intensity = on ? lightIntensity : 0f;
        }
    }
}
