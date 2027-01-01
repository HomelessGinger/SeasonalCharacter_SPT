using EFT.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SeasonalCharacter;

/// <summary>The buttons and the points, next to the tabs. The buttons are copies of the screen's own Back button.</summary>
internal sealed class EditorBar
{
    private readonly SeasonalPerksList _list;
    private readonly DefaultUIButton _edit, _save, _cancel;
    private readonly TextMeshProUGUI _points;

    public EditorBar(SeasonalPerksList list, Action edit, Action cancel, Action save)
    {
        _list = list;
        // The cards are a little wider than the visible part of the tab, which would hide the checkboxes on the right.
        foreach (var box in new[] { list._commonPerksContainer, list._positivePerksContainer, list._negativePerksContainer })
        {
            if (box.GetComponent<GridLayoutGroup>() is { } grid) grid.cellSize = new Vector2(764, grid.cellSize.y);
        }
        var model = list.GetComponentInParent<InventoryScreen>(true)?.transform.Find("BackButton")?.GetComponent<DefaultUIButton>()
            ?? throw new InvalidOperationException("the screen has no Back button to copy");
        var bar = Place(new GameObject("SeasonalCharacterEditor").AddComponent<RectTransform>(), list.transform, 940, 640);
        bar.anchoredPosition = new Vector2(940, 21);
        bar.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;

        _edit = AddButton(model, bar, "EDIT", 0, edit);
        _save = AddButton(model, bar, "SAVE", 280, save);
        _cancel = AddButton(model, bar, "CANCEL", 460, cancel);

        _points = UnityEngine.Object.Instantiate(list._personalPerkTemplate._name.gameObject).GetComponent<TextMeshProUGUI>();
        Place(_points.rectTransform, bar, 0, 280);
        _points.enableAutoSizing = false;
        _points.enableWordWrapping = false;
        _points.fontSize = 24;
        _points.alignment = TextAlignmentOptions.MidlineLeft;
    }

    private static DefaultUIButton AddButton(DefaultUIButton model, RectTransform bar, string text, float x, Action click)
    {
        var button = UnityEngine.Object.Instantiate(model.gameObject).GetComponent<DefaultUIButton>();
        button.name = $"SeasonalCharacter{text}";
        Place(button.GetComponent<RectTransform>(), bar, x, 170);
        button.SetRawText(Words.Say(text), 28);
        button.OnClick.RemoveAllListeners();
        button.OnClick.AddListener(click);
        return button;
    }

    private static RectTransform Place(RectTransform rect, Transform parent, float x, float width)
    {
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = new Vector2(0, 1);
        rect.pivot = new Vector2(0, 0.5f);
        rect.sizeDelta = new Vector2(width, 36);
        rect.anchoredPosition = new Vector2(x, -18);
        return rect;
    }

    /// <summary>Whether it's on this list and still exists.</summary>
    public bool BelongsTo(SeasonalPerksList list) => _list == list && _edit != null;

    public void ShowViewing() => Show(viewing: true, editing: false);

    public void Hide() => Show(viewing: false, editing: false);

    public void ShowEditing(int points, bool canSave)
    {
        Show(viewing: false, editing: true);
        var color = points < 0 ? "<color=#c40000>" : "";
        _points.text = Words.Say("POINTS LEFT: {0}", $"{color}{points:+0;-0;0}");
        _save.Interactable = canSave;
    }

    private void Show(bool viewing, bool editing)
    {
        _edit.gameObject.SetActive(viewing);
        _save.gameObject.SetActive(editing);
        _cancel.gameObject.SetActive(editing);
        _points.gameObject.SetActive(editing);
    }
}
