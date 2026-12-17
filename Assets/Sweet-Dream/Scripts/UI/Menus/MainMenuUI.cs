using UnityEngine;
using UnityEngine.UIElements;

[RequireComponent(typeof(UIDocument))]
public class MainMenuUI : MonoBehaviour
{
    [SerializeField] private MainMenu menu;

    private VisualElement root;
    private readonly VisualElement[] items = new VisualElement[3];

    private void OnEnable()
    {
        root = GetComponent<UIDocument>().rootVisualElement;
        string[] names = { "play", "options", "quit" };
        for (int i = 0; i < 3; i++)
        {
            int idx = i;
            items[i] = root.Q<VisualElement>(names[i]);
            if (items[i] == null) continue;
            items[i].RegisterCallback<PointerEnterEvent>(e => menu.SetCurrent(idx));
            items[i].RegisterCallback<ClickEvent>(e => Activate(idx));
        }
        if (menu != null) menu.onHighlight += Select;
    }

    private void OnDisable()
    {
        if (menu != null) menu.onHighlight -= Select;
    }

    private void Update()
    {
        if (root == null || menu == null) return;
        root.style.display = menu.MainOpen ? DisplayStyle.Flex : DisplayStyle.None;
    }

    private void Select(int index)
    {
        for (int i = 0; i < 3; i++)
        {
            if (items[i] == null) continue;
            if (i == index) items[i].AddToClassList("item--selected");
            else items[i].RemoveFromClassList("item--selected");
        }
    }

    private void Activate(int i)
    {
        menu.SetCurrent(i);
        if (i == MainMenu.ItemPlay) menu.PlayGame();
        else if (i == MainMenu.ItemOptions) menu.OpenOptions();
        else menu.QuitGame();
    }
}
