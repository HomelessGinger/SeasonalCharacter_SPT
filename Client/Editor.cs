using System.Text.Json.Nodes;
using Comfort.Common;
using EFT;
using EFT.SeasonalPerks;
using EFT.UI;
using HarmonyLib;
using SPTushonka.Common.Http;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Il2CppList = Il2CppSystem.Collections.Generic;

namespace SeasonalCharacter;

/// <summary>
/// Changes the modifiers of an existing character, on the Modifiers tab. The tab uses the same cards as the page in character
/// creation, only locked, so editing shows all of them unlocked. The game can swap a character's modifiers while it runs.
/// </summary>
internal static class Editor
{
    private static SeasonalPerksList? _list;
    private static Profile? _profile;
    private static bool _editing;
    private static readonly HashSet<string> Had = [];
    private static readonly HashSet<string> Picked = [];
    private static EditorBar? _bar;

    /// <summary>The tab was opened, which always starts with only looking.</summary>
    public static void Opened(SeasonalPerksList list, Profile profile)
    {
        (_list, _profile, _editing) = (list, profile, false);
        if (_bar is null || !_bar.BelongsTo(list)) _bar = new EditorBar(list, Start, Cancel, Save);
        var inRaid = Singleton<GameWorld>.Instantiated && Singleton<GameWorld>.Instance.TryCast<HideoutGameWorld>() is null;
        if (ServerInfo.CanEdit && !inRaid && profile.Side != EPlayerSide.Savage) _bar.ShowViewing();
        else _bar.Hide();
    }

    private static void Start()
    {
        if (_profile?.Perks is not { } perks || _list is null) return;
        _editing = true;
        Had.Clear();
        foreach (var p in perks._activeCommonPerks) Had.Add(p.Id.ToString());
        foreach (var p in perks._activePersonalPerks) Had.Add(p.Id.ToString());
        Picked.Clear();
        Picked.UnionWith(Had);
        foreach (var id in Had) Choice.Now.Pick(id);
        Refresh();
    }

    private static void Cancel()
    {
        _editing = false;
        _list?.Refresh();
        _bar?.ShowViewing();
    }

    public static void Clicked(SeasonalPersonalPerkView card)
    {
        if (!_editing || _list is null || card._readOnly || card._status == SeasonalPersonalPerkView.ESelectionStatus.Locked || !card.transform.IsChildOf(_list.transform)) return;
        Toggle(card._perk.Id.ToString());
    }

    private static void Toggle(string id)
    {
        if (!Picked.Remove(id)) Picked.Add(id);
        Refresh();
    }

    private static void Switch(string from, string to)
    {
        if (from == to) return;
        Choice.Now.Pick(to);
        if (Picked.Remove(from)) Picked.Add(to);
        Refresh();
    }

    /// <summary>The character's seasons, and anything else it has.</summary>
    private static bool Shows(string id) => Choice.Now.Shows(id) || Had.Contains(id) && !Choice.Now.Has(id);

    private static bool Stuck(string id) => Had.Contains(id) && (ServerInfo.Permanent.Contains(id) || Choice.Now.Requires(id));

    private static void Refresh()
    {
        if (_list is null || _profile?.Perks is not { } perks) return;
        var selected = new Il2CppList.List<PersonalPerk>();
        foreach (var p in perks._allPersonalPerks) if (Picked.Contains(p.Id.ToString())) selected.Add(p);
        var chosen = selected.Cast<Il2CppList.IReadOnlyCollection<PersonalPerk>>();

        foreach (var p in perks._allCommonPerks)
        {
            _list.ShowCommonPerk(p);
            var id = p.Id.ToString();
            foreach (var card in _list._commonPerksContainer.GetComponentsInChildren<SeasonalCommonPerkView>(false))
                if (CommonToggles.IdOf(card) == id)
                {
                    card.transform.SetAsLastSibling();
                    CommonToggles.Attach(card, id, _list._personalPerkTemplate, Picked.Contains, Stuck(id) ? null : Toggle);
                    CardExtras.Versions(card.transform, id, card._name, _ => null, Stuck(id) ? null : to => Switch(id, to));
                    card.gameObject.SetActive(Shows(id));
                }
        }

        var (order, common) = (new List<string>(), new Dictionary<string, Transform>());
        foreach (var p in perks._allCommonPerks) order.Add(p.Id.ToString());
        foreach (var card in _list._commonPerksContainer.GetComponentsInChildren<SeasonalCommonPerkView>(false))
            if (CommonToggles.IdOf(card) is { } id) common[id] = card.transform;
        Choice.Sort(order, common);

        foreach (var p in perks._allPersonalPerks) _list.ShowPersonalPerk(p);
        var cards = new Dictionary<string, SeasonalPersonalPerkView>();
        foreach (var box in new[] { _list._negativePerksContainer, _list._positivePerksContainer })
            foreach (var card in box.GetComponentsInChildren<SeasonalPersonalPerkView>(false))
                if (card._perk is not null) cards[card._perk.Id.ToString()] = card;
        var points = 0;
        var worth = new Dictionary<string, int>();
        foreach (var p in perks._allPersonalPerks) worth[p.Id.ToString()] = p.Points;
        foreach (var p in perks._allPersonalPerks)
        {
            var id = p.Id.ToString();
            if (Picked.Contains(id)) points += p.Points;
            if (!cards.TryGetValue(id, out var card)) continue;
            card.transform.SetAsLastSibling(); // the order of the page in character creation
            card.Show(p, chosen, _list._imageLoader, Stuck(id));
            CardExtras.Versions(card.transform, id, card._name, x => worth.TryGetValue(x, out var w) ? $"{w:+0;-0}" : null, Stuck(id) ? null : to => Switch(id, to));
            card.gameObject.SetActive(Shows(id));
        }
        Choice.Sort([.. worth.Keys], cards.ToDictionary(c => c.Key, c => c.Value.transform));

        SeasonalPerksList.SetSectionActive(_list._commonPerksGO, _list._commonPerksContainer, perks._allCommonPerks.Count > 0);
        SeasonalPerksList.SetSectionActive(_list._positivePerksGO, _list._positivePerksContainer, true);
        SeasonalPerksList.SetSectionActive(_list._negativePerksGO, _list._negativePerksContainer, true);
        _bar?.ShowEditing(points, points >= 0 && !Picked.SetEquals(Had));
    }

    private static void Save()
    {
        var permanent = Picked.Where(x => !Had.Contains(x) && ServerInfo.Permanent.Contains(x)).Select(x => LocalizationExtensions.Localized($"{x} name", null)).ToList();
        if (permanent.Count == 0) Send();
        else Ask($"You can't remove this again later: {string.Join(", ", permanent)}.\n\nSave anyway?", "Permanent modifier", Send);
    }

    private static void Send()
    {
        if (_profile?.Perks is not { } perks) return;
        string? problem;
        try
        {
            var request = new JsonObject { ["modifiers"] = new JsonArray([.. Picked.Select(x => (JsonNode)x)]) };
            var reply = JsonNode.Parse(RequestHandler.PostJson("/seasonalcharacter/edit", request.ToJsonString()))!.AsObject();
            problem = (string?)reply["error"];
            if (problem is null)
            {
                Apply(_profile, perks, reply);
                Cancel();
                return;
            }
        }
        catch (Exception e)
        {
            Plugin.Log.LogError($"Saving the modifiers failed: {e}");
            problem = "Something went wrong. BepInEx/LogOutput.log has the details. Restart the game before playing on.";
        }
        Ask(problem, "Modifiers not saved", null);
    }

    /// <summary>The server has changed the character it saves. The game has its own copy, which it sends back after a raid, so that needs the same changes.</summary>
    private static void Apply(Profile profile, PerkManager perks, JsonObject reply)
    {
        var known = new HashSet<string>();
        foreach (var p in perks._allCommonPerks) known.Add(p.Id.ToString());
        foreach (var p in perks._allPersonalPerks) known.Add(p.Id.ToString());
        var ids = new Il2CppList.List<MongoID>();
        foreach (var id in reply["modifiers"]!.AsArray().Select(x => (string)x!).Where(known.Contains)) ids.Add(new MongoID(id));
        perks.ReplacePerks(ids.Cast<Il2CppList.IReadOnlyCollection<MongoID>>());

        var allergy = new Il2CppList.Dictionary<MongoID, AllergyPerkEffectParametersData>();
        foreach (var (id, items) in reply["allergy"]!.AsObject())
        {
            var targets = new Il2CppList.List<MongoID>();
            foreach (var item in items!.AsArray()) targets.Add(new MongoID((string)item!));
            allergy[new MongoID(id)] = new AllergyPerkEffectParametersData { TargetItems = targets };
        }
        perks.ReplacePerkEffectParameters(new SeasonalPerkEffectParametersData { Allergy = allergy });

        foreach (var (name, points) in reply["skills"]!.AsObject())
            if (Enum.TryParse<ESkillId>(name, out var id)) profile.Skills.GetSkill(id)?.SetCurrent((float)points!, true);
        foreach (var (id, standing) in reply["standing"]!.AsObject())
            if (profile.TradersInfo.TryGetValue(new MongoID(id), out var trader)) trader.SetStanding((double)standing!);

        // The game keeps a trader's offers for 20 seconds, and a modifier can change them.
        if (ItemUiContext.Instance.Session?.TryCast<ClientBackendSession>()?._traders is { } traders) foreach (var t in traders) t.ResetAssortmentTimeout();
    }

    private static void Ask(string text, string title, Action? yes)
    {
        Il2CppSystem.Action accept = yes ?? (() => { });
        Il2CppSystem.Action? cancel = yes is null ? null : (Action)(() => { });
        ItemUiContext.Instance.ShowMessageWindow(text, accept, cancel, title, 0f, true, TextAlignmentOptions.Center, true, false);
    }
}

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
            if (box.GetComponent<GridLayoutGroup>() is { } grid) grid.cellSize = new Vector2(764, grid.cellSize.y);
        var model = list.GetComponentInParent<InventoryScreen>(true)?.transform.Find("BackButton")?.GetComponent<DefaultUIButton>()
            ?? throw new InvalidOperationException("the screen has no Back button to copy");
        var bar = Place(new GameObject("SeasonalCharacterEditor").AddComponent<RectTransform>(), list.transform, 940, 640);
        bar.anchoredPosition = new Vector2(940, 21);
        bar.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;

        _edit = Button("EDIT", 0, edit);
        _save = Button("SAVE", 280, save);
        _cancel = Button("CANCEL", 460, cancel);
        _points = UnityEngine.Object.Instantiate(list._personalPerkTemplate._name.gameObject).GetComponent<TextMeshProUGUI>();
        Place(_points.rectTransform, bar, 0, 280);
        (_points.enableAutoSizing, _points.enableWordWrapping, _points.fontSize) = (false, false, 24);
        _points.alignment = TextAlignmentOptions.MidlineLeft;

        DefaultUIButton Button(string text, float x, Action click)
        {
            var button = UnityEngine.Object.Instantiate(model.gameObject).GetComponent<DefaultUIButton>();
            button.name = $"SeasonalCharacter{text}";
            Place(button.GetComponent<RectTransform>(), bar, x, 170);
            button.SetRawText(text, 28);
            button.OnClick.RemoveAllListeners();
            button.OnClick.AddListener(click);
            return button;
        }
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

    public bool BelongsTo(SeasonalPerksList list) => _list == list && _edit != null;

    public void ShowViewing() => Show(true, false);
    public void Hide() => Show(false, false);

    public void ShowEditing(int points, bool canSave)
    {
        Show(false, true);
        _points.text = $"POINTS LEFT: {(points < 0 ? "<color=#c40000>" : "")}{points:+0;-0;0}";
        _save.Interactable = canSave;
    }

    private void Show(bool viewing, bool editing)
    {
        _edit.gameObject.SetActive(viewing);
        foreach (var part in new[] { _save.gameObject, _cancel.gameObject, _points.gameObject }) part.SetActive(editing);
    }
}

[HarmonyPatch(typeof(SeasonalPerksList), nameof(SeasonalPerksList.Show))]
internal static class EditorPatch
{
    private static void Postfix(SeasonalPerksList __instance, Profile profile)
    {
        try { TabLogo.Show(__instance); }
        catch (Exception e) { Plugin.Log.LogError($"The season's name couldn't be shown: {e}"); }
        try { Editor.Opened(__instance, profile); }
        catch (Exception e) { Plugin.Log.LogError($"The Edit button couldn't be added: {e}"); }
    }
}

[HarmonyPatch(typeof(SeasonalPersonalPerkView), nameof(SeasonalPersonalPerkView.OnPointerClick))]
internal static class EditorClickPatch
{
    private static void Postfix(SeasonalPersonalPerkView __instance) => Editor.Clicked(__instance);
}

[HarmonyPatch(typeof(SeasonalPersonalPerkView), nameof(SeasonalPersonalPerkView.Show))]
internal static class PermanentPatch
{
    private static void Postfix(SeasonalPersonalPerkView __instance, PersonalPerk perk)
    {
        Mark(__instance._description, perk.Id.ToString());
        CardExtras.Tag(__instance._points, perk.Id.ToString());
        CardExtras.Versions(__instance.transform, perk.Id.ToString(), __instance._name, _ => null, null);
    }

    /// <summary>Says so on the card if a modifier can't be removed later. When nothing can, there's no need to. Required ones have a tag that says it.</summary>
    public static void Mark(TextMeshProUGUI description, string id)
    {
        const string note = "\n<color=#b8a878>• Can't be removed later</color>";
        if (ServerInfo.CanEdit && ServerInfo.Permanent.Contains(id) && !Choice.Now.Requires(id) && !description.text.EndsWith(note)) description.text += note;
    }
}
