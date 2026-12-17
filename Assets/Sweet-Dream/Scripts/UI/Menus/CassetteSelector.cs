using UnityEngine;
using UnityEngine.InputSystem;

public class CassetteSelector : MonoBehaviour
{
    [System.Serializable]
    public class Entry
    {
        public Transform cassette;
        public Collider hitCollider;
        public Renderer outline;
        [HideInInspector] public Vector3 basePos;
        [HideInInspector] public float amount;
    }

    [SerializeField] private MainMenu menu;
    [SerializeField] private Entry[] entries = new Entry[4]; // General, Sonidos, Controles, Creditos
    [SerializeField] private float liftHeight = 0.6f;
    [SerializeField] private float speed = 7f;
    [SerializeField] private LayerMask hitMask = ~0;

    private int hover = -1;
    private MaterialPropertyBlock mpb;
    private int kbIndex = -1;
    private Vector2 lastMouse;
    private Camera cam;
    private static readonly int GlowId = Shader.PropertyToID("_Glow");

    private void OnEnable()
    {
        MenuInputs.OnNavigate += HandleNavigate;
        MenuInputs.OnSubmit += HandleSubmit;
    }

    private void OnDisable()
    {
        MenuInputs.OnNavigate -= HandleNavigate;
        MenuInputs.OnSubmit -= HandleSubmit;
    }

    private void Start()
    {
        mpb = new MaterialPropertyBlock();
        foreach (var e in entries) if (e.cassette != null) e.basePos = e.cassette.position;
    }

    private bool Interactive => menu != null && menu.State == MainMenu.MenuState.Cassettes;

    private void Update()
    {
        if (menu == null) return;
        if (cam == null) cam = Camera.main;

        hover = -1;
        if (Interactive && cam != null && Mouse.current != null)
        {
            Vector2 mp = Mouse.current.position.ReadValue();
            if ((mp - lastMouse).sqrMagnitude > 1f) kbIndex = -1;
            lastMouse = mp;
            Ray ray = cam.ScreenPointToRay(mp);
            RaycastHit hit;
            if (Physics.Raycast(ray, out hit, 500f, hitMask, QueryTriggerInteraction.Ignore))
            {
                for (int i = 0; i < entries.Length; i++)
                    if (entries[i].hitCollider == hit.collider) hover = i;
            }
            if (hover >= 0 && Mouse.current.leftButton.wasPressedThisFrame) menu.SelectTab(hover);
        }
        if (!Interactive) kbIndex = -1;

        for (int i = 0; i < entries.Length; i++)
        {
            var e = entries[i];
            if (e.cassette == null) continue;
            bool selected = menu.State == MainMenu.MenuState.Screen && menu.CurrentTab == i;
            bool on = selected || (Interactive && (hover == i || (hover < 0 && kbIndex == i)));
            e.amount = Mathf.MoveTowards(e.amount, on ? 1f : 0f, Time.unscaledDeltaTime * speed);
            float k = e.amount * e.amount * (3f - 2f * e.amount);
            e.cassette.position = e.basePos + Vector3.up * (liftHeight * k);
            if (e.outline != null)
            {
                e.outline.enabled = e.amount > 0.01f;
                e.outline.GetPropertyBlock(mpb); mpb.SetFloat(GlowId, k); e.outline.SetPropertyBlock(mpb);
            }
        }
    }

    private void HandleNavigate(Vector2 input)
    {
        if (!Interactive) return;
        if (kbIndex < 0) { kbIndex = 0; return; }
        int col = kbIndex % 2, row = kbIndex / 2;
        if (input.x > 0.5f) col = 1; else if (input.x < -0.5f) col = 0;
        if (input.y > 0.5f) row = 0; else if (input.y < -0.5f) row = 1;
        kbIndex = row * 2 + col;
    }

    private void HandleSubmit()
    {
        if (Interactive && kbIndex >= 0) menu.SelectTab(kbIndex);
    }
}
