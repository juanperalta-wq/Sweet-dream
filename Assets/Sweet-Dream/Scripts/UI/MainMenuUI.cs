using UnityEngine;
using UnityEngine.UIElements;

[RequireComponent(typeof(UIDocument))]
public class MainMenuUI : MonoBehaviour
{
    [SerializeField] private MainMenu menu;
    [SerializeField] private GameObject botonPlay;
    [SerializeField] private GameObject botonOption;
    [SerializeField] private GameObject botonQuit;

    private VisualElement root;
    private VisualElement[] items = new VisualElement[3];
    private GameObject[] targets = new GameObject[3];
    private int selected = -1;

    private void OnEnable()
    {
        root = GetComponent<UIDocument>().rootVisualElement;
        targets[0] = botonPlay; targets[1] = botonOption; targets[2] = botonQuit;
        string[] names = { "play", "options", "quit" };
        for (int i = 0; i < 3; i++)
        {
            int idx = i;
            items[i] = root.Q<VisualElement>(names[i]);
            if (items[i] == null) continue;
            items[i].RegisterCallback<PointerEnterEvent>(e => menu.SetCurrent(targets[idx]));
            items[i].RegisterCallback<ClickEvent>(e => Activate(idx));
        }
        if (menu != null) menu.onHighlight += HandleHighlight;
    }

    private void OnDisable()
    {
        if (menu != null) menu.onHighlight -= HandleHighlight;
    }

    private void Update()
    {
        if (root == null || menu == null) return;
        root.style.display = menu.Canvas.activeSelf ? DisplayStyle.Flex : DisplayStyle.None;
    }

    private void HandleHighlight(GameObject go)
    {
        for (int i = 0; i < 3; i++) if (targets[i] == go) Select(i);
    }

    private void Select(int index)
    {
        selected = index;
        for (int i = 0; i < 3; i++)
        {
            if (items[i] == null) continue;
            if (i == index) items[i].AddToClassList("item--selected"); else items[i].RemoveFromClassList("item--selected");
        }
    }

    private void Activate(int i)
    {
        menu.SetCurrent(targets[i]);
        if (i == 0) menu.PlayGame();
        else if (i == 1) menu.OpenOptions();
        else menu.QuitGame();
    }
}
