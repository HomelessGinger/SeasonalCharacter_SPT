using System.Text.Json.Nodes;
using Comfort.Common;
using EFT;
using EFT.SeasonalPerks;
using EFT.UI;
using SPTushonka.Common.Http;
using UnityEngine;
using Il2CppList = Il2CppSystem.Collections.Generic;

namespace SeasonalCharacter;

/// <summary>
/// Changes the modifiers and seasons of an existing character, on the Modifiers tab. The tab uses the same cards as the page in character
/// creation, only locked, so editing shows all of them unlocked. The game can swap a character's modifiers while it runs.
/// </summary>
internal static class Editor
{
    private static SeasonalPerksList? _list;
    private static Profile? _profile;
    private static EditorBar? _bar;
    private static SeasonRow? _seasons;
    private static bool _editing;

    /// <summary>The modifiers the character has.</summary>
    private static readonly HashSet<string> Had = [];
    private static readonly HashSet<string> HadSeasons = [];

    /// <summary>The modifiers it gets if this is saved.</summary>
    private static readonly HashSet<string> Picked = [];

    /// <summary>Modifiers that open tasks and were added since the start. The game only gets its list of tasks at the start.</summary>
    public static readonly HashSet<string> TasksMissing = [];

    private static readonly SeasonSwitch Switcher = new(Had, HadSeasons, Picked);

    /// <summary>The tab was opened, which always starts with only looking.</summary>
    public static void Opened(SeasonalPerksList list, Profile profile)
    {
        _list = list;
        _profile = profile;
        _editing = false;
        if (_bar is null || !_bar.BelongsTo(list)) _bar = new EditorBar(list, Start, Cancel, Save);
        if (_seasons is null || !_seasons.BelongsTo(list)) _seasons = new SeasonRow(list, ToggleSeason);
        _seasons.Hide();
        var inRaid = Singleton<GameWorld>.Instantiated && Singleton<GameWorld>.Instance.TryCast<HideoutGameWorld>() is null;
        if (ServerInfo.CanEdit && !inRaid && profile.Side != EPlayerSide.Savage) _bar.ShowViewing();
        else _bar.Hide();
    }

    private static void Start()
    {
        if (_profile?.Perks is not { } perks || _list is null) return;
        _editing = true;
        Had.Clear();
        foreach (var perk in perks._activeCommonPerks) Had.Add(perk.Id.ToString());
        foreach (var perk in perks._activePersonalPerks) Had.Add(perk.Id.ToString());
        Picked.Clear();
        Picked.UnionWith(Had);
        foreach (var id in Had) Choice.Now.Pick(id);
        HadSeasons.Clear();
        HadSeasons.UnionWith(Choice.Now.Seasons);
        Refresh();
    }

    private static void Cancel()
    {
        Choice.Now = new(HadSeasons);
        StopEditing();
    }

    private static void StopEditing()
    {
        _editing = false;
        _seasons?.Hide();
        _list?.Refresh();
        _bar?.ShowViewing();
    }

    public static void Clicked(SeasonalPersonalPerkView card)
    {
        if (!_editing || _list is null) return;
        if (card._readOnly || card._status == SeasonalPersonalPerkView.ESelectionStatus.Locked) return;
        if (!card.transform.IsChildOf(_list.transform)) return;
        Toggle(card._perk.Id.ToString());
    }

    private static void Toggle(string id)
    {
        var on = !Picked.Contains(id);
        var changed = Links.With(id, on);
        if (on) Picked.UnionWith(changed.Where(x => x == id || !IsFixed(x)));
        else Picked.ExceptWith(changed);
        Refresh();
    }

    private static void ToggleSeason(string season)
    {
        if (!_editing) return;
        if (!Choice.Now.Seasons.Contains(season))
        {
            Switcher.Add(season);
        }
        else if (Switcher.Remove(season) is { } permanent)
        {
            var name = SeasonList.All.First(s => s.Id == season).Name;
            UiHelpers.Ask(Words.Say("{0} can't be removed, so your character has to keep {1}.", NameOf(permanent), name), Words.Say("Season stays"), null);
            return;
        }
        Refresh();
    }

    private static string NameOf(string id) => Words.Find($"{id} name") ?? id;

    /// <summary>Another version of a modifier was clicked. If the old one was picked, the new one takes its place.</summary>
    private static void Switch(string from, string to)
    {
        if (from == to) return;
        Choice.Now.Pick(to);
        var wasPicked = Picked.Remove(from);
        Refresh();
        // The seasons can differ in what goes together, so the other version may not fit with the rest.
        if (!wasPicked || IsLocked(to)) return;
        Picked.Add(to);
        Refresh();
    }

    private static bool IsLocked(string id)
    {
        if (_list is null) return false;
        foreach (var card in PersonalCards(_list))
        {
            if (card._perk?.Id.ToString() == id) return card._status == SeasonalPersonalPerkView.ESelectionStatus.Locked;
        }
        return false;
    }

    private static IEnumerable<SeasonalPersonalPerkView> PersonalCards(SeasonalPerksList list)
    {
        foreach (var card in list._negativePerksContainer.GetComponentsInChildren<SeasonalPersonalPerkView>(false)) yield return card;
        foreach (var card in list._positivePerksContainer.GetComponentsInChildren<SeasonalPersonalPerkView>(false)) yield return card;
    }

    /// <summary>The character's seasons, and anything else it has.</summary>
    private static bool Shows(string id) => Choice.Now.Shows(id) || (Had.Contains(id) && !Choice.Now.Has(id));

    /// <summary>Whether it can't be removed, or can't be added any more.</summary>
    private static bool IsFixed(string id)
    {
        if (Had.Contains(id)) return ServerInfo.Permanent.Contains(id) || Choice.Now.Requires(id) || Links.ThatNeed(id).Any(x => Had.Contains(x) && IsFixed(x));
        return ServerInfo.AtStartOnly.Contains(id) || (Links.NeededBy(id) is { } needed && !Had.Contains(needed) && IsFixed(needed));
    }

    private static void Refresh()
    {
        if (_list is null || _profile?.Perks is not { } perks) return;
        _seasons?.Show();
        ShowCommonCards(_list, perks);
        ShowPersonalCards(_list, perks);
        ShowSection<SeasonalCommonPerkView>(_list._commonPerksGO, _list._commonPerksContainer);
        ShowSection<SeasonalPersonalPerkView>(_list._positivePerksGO, _list._positivePerksContainer);
        ShowSection<SeasonalPersonalPerkView>(_list._negativePerksGO, _list._negativePerksContainer);

        var points = 0;
        foreach (var perk in perks._allPersonalPerks)
        {
            if (Picked.Contains(perk.Id.ToString())) points += perk.Points;
        }
        var changed = !Picked.SetEquals(Had) || !Choice.Now.Seasons.SetEquals(HadSeasons);
        _bar?.ShowEditing(points, points >= 0 && changed);
    }

    /// <summary>Hides a section without any cards, along with its heading.</summary>
    private static void ShowSection<T>(GameObject section, Transform box) where T : Component =>
        SeasonalPerksList.SetSectionActive(section, box, box.GetComponentsInChildren<T>(true).Any(card => card.gameObject.activeSelf));

    private static void ShowCommonCards(SeasonalPerksList list, PerkManager perks)
    {
        var order = new List<string>();
        foreach (var perk in perks._allCommonPerks)
        {
            list.ShowCommonPerk(perk);
            var id = perk.Id.ToString();
            order.Add(id);
            foreach (var card in list._commonPerksContainer.GetComponentsInChildren<SeasonalCommonPerkView>(false))
            {
                if (CommonToggles.IdOf(card) == id) ShowCommonCard(list, card, id);
            }
        }

        var cards = new Dictionary<string, Transform>();
        foreach (var card in list._commonPerksContainer.GetComponentsInChildren<SeasonalCommonPerkView>(false))
        {
            if (CommonToggles.IdOf(card) is { } id) cards[id] = card.transform;
        }
        Choice.Sort(order, cards);
    }

    private static void ShowCommonCard(SeasonalPerksList list, SeasonalCommonPerkView card, string id)
    {
        var isFixed = IsFixed(id);
        CommonToggles.Attach(card, id, list._personalPerkTemplate, Picked.Contains, isFixed ? null : Toggle);
        CardExtras.Versions(card.transform, id, card._name, null, isFixed ? null : to => Switch(id, to));
        card.gameObject.SetActive(Shows(id));
    }

    private static void ShowPersonalCards(SeasonalPerksList list, PerkManager perks)
    {
        var picked = new Il2CppList.List<PersonalPerk>();
        var points = new Dictionary<string, int>();
        foreach (var perk in perks._allPersonalPerks)
        {
            var id = perk.Id.ToString();
            points[id] = perk.Points;
            if (Picked.Contains(id)) picked.Add(perk);
        }
        var pickedPerks = picked.Cast<Il2CppList.IReadOnlyCollection<PersonalPerk>>();

        foreach (var perk in perks._allPersonalPerks) list.ShowPersonalPerk(perk);
        var cards = new Dictionary<string, SeasonalPersonalPerkView>();
        foreach (var card in PersonalCards(list))
        {
            if (card._perk is not null) cards[card._perk.Id.ToString()] = card;
        }
        foreach (var perk in perks._allPersonalPerks)
        {
            var id = perk.Id.ToString();
            if (!cards.TryGetValue(id, out var card)) continue;
            var isFixed = IsFixed(id);
            card.Show(perk, pickedPerks, list._imageLoader, isFixed);
            CardExtras.Versions(card.transform, id, card._name, PointsOf, isFixed ? null : to => Switch(id, to));
            card.gameObject.SetActive(Shows(id));
        }
        Choice.Sort([.. points.Keys], cards.ToDictionary(c => c.Key, c => c.Value.transform));

        string? PointsOf(string id) => points.TryGetValue(id, out var worth) ? $"{worth:+0;-0}" : null;
    }

    private static void Save()
    {
        var permanent = Picked
            .Where(id => !Had.Contains(id) && ServerInfo.Permanent.Contains(id))
            .Select(NameOf)
            .ToList();
        if (permanent.Count == 0) Send();
        else
        {
            var question = $"{Words.Say("You can't remove this again later: {0}.", string.Join(", ", permanent))}\n\n{Words.Say("Save anyway?")}";
            UiHelpers.Ask(question, Words.Say("Permanent modifier"), Send);
        }
    }

    private static void Send()
    {
        if (_profile?.Perks is not { } perks) return;
        string? problem;
        try
        {
            var request = new JsonObject
            {
                ["modifiers"] = new JsonArray([.. Picked.Select(id => (JsonNode)id)]),
                ["seasons"] = new JsonArray([.. Choice.Now.Seasons.Select(id => (JsonNode)id)]),
            };
            var reply = JsonNode.Parse(RequestHandler.PostJson("/seasonalcharacter/edit", request.ToJsonString()))!.AsObject();
            problem = (string?)reply["error"];
            if (problem is null)
            {
                EditReply.Apply(_profile, perks, reply);
                Market.Edited(_profile);
                TasksMissing.IntersectWith(Picked);
                TasksMissing.UnionWith(Picked.Where(id => !Had.Contains(id) && CustomEffects.Has(id, MoreEffects.Tasks)));
                if (_list is not null) TabLogo.Show(_list);
                StopEditing();
                return;
            }
        }
        catch (Exception e)
        {
            Plugin.Log.LogError($"Saving the modifiers failed: {e}");
            problem = Words.Say("Something went wrong. BepInEx/LogOutput.log has the details. Restart the game before playing on.");
        }
        UiHelpers.Ask(problem, Words.Say("Modifiers not saved"), null);
    }
}
