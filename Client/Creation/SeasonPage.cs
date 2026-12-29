using EFT.UI;
using Il2CppInterop.Runtime.Injection;
using TMPro;

namespace SeasonalCharacter;

/// <summary>
/// The page that asks which seasons to use, before the Common Modifiers page. It's a copy of that page with other things on it
/// (see SeasonTiles), so the game opens, fades and closes it like its own.
/// </summary>
internal static class SeasonPage
{
    private const string PageName = "SeasonalCharacterSeasons";

    /// <summary>The patches the page needs are in place.</summary>
    public static bool Ready;

    private static EftAccountSideSelectionScreen? _screen;
    private static SeasonalCommonPerksState? _page;

    /// <summary>Character creation has just started, so the page hasn't been added yet.</summary>
    private static bool _fresh;

    /// <summary>
    /// The page starts with nothing chosen (see Add). This is for when it can't be shown: the game's newest season, or without the
    /// patches the first one, since the server half takes that.
    /// </summary>
    public static void Reset()
    {
        _fresh = true;
        var season = Ready ? SeasonList.All.LastOrDefault(s => s.Number is not null) : SeasonList.All.FirstOrDefault();
        Choice.Now = new(season is null ? [] : [season.Id]);
    }

    /// <summary>Puts the page in the list the screen has just made. Next and Back go through that list.</summary>
    public static void Add(SideSelectionState first)
    {
        var screen = first.GetComponentInParent<EftAccountSideSelectionScreen>(true);
        var common = screen?._seasonalCommonPerksState;
        if (screen is null || common is null || SeasonList.None is null) return;
        var commonAt = screen._registeredStates.IndexOf(common);
        if (commonAt < 0) return; // no modifier pages this time
        if (SeasonList.All.Count == 0)
        {
            // Only add-ons, so there's no season to choose, and maybe no common modifier either.
            if (SeasonList.Common.Count == 0) screen._registeredStates.RemoveAt(commonAt);
            return;
        }

        var page = common.transform.parent.Find(PageName)?.GetComponent<SeasonalCommonPerksState>() ?? SeasonTiles.Build(common, PageName);
        screen._registeredStates.Insert(commonAt, page);
        screen.UI.AddDisposable<EftScreenState>(page);
        _screen = screen;
        _page = page;
        // Nothing chosen, so that one click is enough for one season.
        if (_fresh) Choice.Now = new([]);
        try { AddKey(screen, page); }
        catch (Exception e) { Plugin.Log.LogError($"Enter goes on without asking about the seasons: {e}"); }
        _fresh = false;
        SeasonTiles.Refresh();
    }

    /// <summary>The Enter key also goes on, without the button. The screen asks its parts first what they want to do with a key.</summary>
    private static void AddKey(EftAccountSideSelectionScreen screen, SeasonalCommonPerksState page)
    {
        if (!ClassInjector.IsTypeRegisteredInIl2Cpp<SeasonKey>()) ClassInjector.RegisterTypeInIl2Cpp<SeasonKey>();
        var key = page.gameObject.GetComponent<SeasonKey>() ?? page.gameObject.AddComponent<SeasonKey>();
        if (!screen._children.Contains(key)) screen.Add(key);
    }

    public static bool Is(SeasonalCommonPerksState page) => page.name == PageName;

    public static bool IsOpen
    {
        get
        {
            if (_screen?._registeredStates is not { } pages || _page is null) return false;
            var current = _screen._currentSelectedStateIndex;
            return current >= 0 && current < pages.Count && pages[current] == _page;
        }
    }

    /// <summary>Whether this is the Next button, and it was clicked on this page.</summary>
    public static bool IsNext(TweenAnimatedButton button) => _screen is not null && _screen._nextButton?._button == button && IsOpen;

    public static bool CanGoOn => _screen?._nextButton?._button is { _interactable: true };

    /// <summary>The page is about to open. The game only has something to load pictures with once all pages are set up.</summary>
    public static void Opens()
    {
        if (_screen?._seasonalCommonPerksState._imageLoader is { } loader) SeasonTiles.ShowLogos(loader);
    }

    /// <summary>Says what the choice means before going on.</summary>
    public static void Confirm()
    {
        var chosen = Choice.Now.Chosen;
        var hasAddOns = SeasonList.AddOns.Count > 0;
        var andAddOns = hasAddOns ? " and your add-ons" : "";
        var text = chosen.Count switch
        {
            0 when hasAddOns => "You selected zero seasons. Only modifiers from your add-ons will appear in the selection screen.",
            0 => "You selected zero seasons. No modifiers will be applied.",
            1 => $"You selected {chosen[0].Name} as your only season. " +
                $"Only modifiers from this season{andAddOns} will appear in the selection screen.",
            _ => $"You selected {string.Join(", ", chosen.Select(s => s.Name))}. " +
                $"Modifiers from all these seasons{andAddOns} will appear in the selection screen.",
        };
        AskToContinue(text, chosen.Count > 1 ? "YOUR SEASONS" : "YOUR SEASON", () =>
        {
            SetPages();
            _screen!._nextButton.OnClick.Invoke();
        });
    }

    /// <summary>Asks with the game's own window, but with other words on its buttons.</summary>
    private static void AskToContinue(string text, string title, Action yes)
    {
        List<(DefaultUIButton Button, string Text, int Size, bool Raw)> originals = [];
        var shown = ItemUiContext.Instance.ShowMessageWindow(
            text, (Action)Accept, (Action)Restore, title, 0f, true, TextAlignmentOptions.Center, true, false);
        foreach (var window in UnityEngine.Object.FindObjectsOfType<MessageWindow>())
        {
            if (window.WindowContext != shown) continue;
            Relabel(window.AcceptButton, "CONTINUE");
            Relabel(window.CancelButton, "BACK");
        }

        void Relabel(DefaultUIButton button, string words)
        {
            originals.Add((button, button._text, button._fontSize, button._rawText));
            button.SetText(words, button._fontSize, true);
        }

        // The game uses the same window for its other questions.
        void Restore()
        {
            foreach (var (button, words, size, raw) in originals) button.SetText(words, size, raw);
        }

        void Accept()
        {
            Restore();
            yes();
        }
    }

    /// <summary>Leaves out the modifier pages that would have nothing on them.</summary>
    private static void SetPages()
    {
        if (_screen?._registeredStates is not { } pages) return;
        var common = _screen._seasonalCommonPerksState;
        var personal = _screen._seasonalPersonalPerksState;
        PersonalPageOpens.DropOthers(personal);
        Set(common, SeasonList.Common.Any(Choice.Now.Has));
        Set(personal, PersonalPagePatch.HasAny(personal));

        void Set(EftScreenState page, bool wanted)
        {
            if (pages.Contains(page) == wanted) return;
            if (!wanted)
            {
                pages.Remove(page);
                return;
            }
            // The common modifiers come right after this page, the personal ones last.
            pages.Insert(page == personal ? pages.Count : pages.IndexOf(_page!) + 1, page);
        }
    }
}
