using System.Linq;
using Content.Client._RMC14.UserInterface.Machine;
using Content.Shared._RMC14.Intel;
using JetBrains.Annotations;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Maths;

namespace Content.Client._RMC14.Intel;

[UsedImplicitly]
public sealed class ViewIntelObjectivesBui(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private const string PersonalCategory = "rmc-intel-personal";

    private ViewIntelObjectivesWindow? _window;

    private readonly List<(string PlainClue, Control Row, Control? AreaLabel)> _allClueRows = new();
    private readonly Dictionary<string, (ScrollContainer Scroll, BoxContainer Container)> _clueTabs = new();
    private bool _hideAreas;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<ViewIntelObjectivesWindow>();
        Refresh();
    }

    public void Refresh()
    {
        if (_window is not { IsOpen: true })
            return;

        if (!EntMan.TryGetComponent(Owner, out ViewIntelObjectivesComponent? comp))
            return;

        var tree = comp.Tree;
        _window.CurrentPointsLabel.Text = Loc.GetString("rmc-ui-intel-points-value", ("value", tree.Points.Double().ToString("F2")));
        _window.CurrentTierLabel.Text = Loc.GetString("rmc-ui-intel-tier-value", ("value", tree.Tier));
        _window.TotalPointsLabel.Text = Loc.GetString("rmc-ui-intel-total-credits", ("value", tree.TotalEarned.Double().ToString("F2")));
        SetProgressLabelWithGradient(_window.DocumentsLabel, tree.Documents.Current, tree.Documents.Total);
        SetProgressLabelWithGradient(_window.UploadDataLabel, tree.UploadData.Current, tree.UploadData.Total);
        SetProgressLabelWithGradient(_window.RetrieveItemsLabel, tree.RetrieveItems.Current, tree.RetrieveItems.Total);
        SetProgressLabelWithGradient(_window.MiscellaneousLabel, tree.Miscellaneous.Current, tree.Miscellaneous.Total);
        // _window.AnalyzeChemicalsLabel.Text = Loc.GetString("rmc-ui-intel-infinite-progress", ("current", tree.AnalyzeChemicals));
        _window.RescueSurvivorsLabel.Text = Loc.GetString("rmc-ui-intel-infinite-progress", ("current", tree.RescueSurvivors));
        _window.RecoverCorpsesLabel.Text = Loc.GetString("rmc-ui-intel-infinite-progress", ("current", tree.RecoverCorpses));
        SetStatusLabelColor(_window.ColonyCommunicationsLabel, tree.ColonyCommunications);
        SetStatusLabelColor(_window.ColonyPowerLabel, tree.ColonyPower);

        _allClueRows.Clear();

        PopulateChemicalsTab(comp.Tree);

        var hasPersonal = comp.PersonalClues.Count > 0;
        if (hasPersonal)
            UpdateClueTab(PersonalCategory, comp.PersonalClues.Values);

        foreach (var (category, clues) in comp.Tree.Clues)
            UpdateClueTab(category, clues.Values);

        SyncPersonalTab(hasPersonal);

        if (_window.CluesSearchBar != null)
        {
            _window.CluesSearchBar.OnTextChanged -= OnSearchChanged;
            _window.CluesSearchBar.OnTextChanged += OnSearchChanged;
        }

        if (_window.HideAreasButton != null)
        {
            _window.HideAreasButton.OnPressed -= OnHideAreasPressed;
            _window.HideAreasButton.OnPressed += OnHideAreasPressed;
            UpdateHideAreasButton();
        }

        ApplyFilter(_window.CluesSearchBar?.Text.Trim() ?? string.Empty);
        ApplyAreaVisibility();
    }

    private void SyncPersonalTab(bool hasPersonal)
    {
        if (_window == null || !_clueTabs.TryGetValue(PersonalCategory, out var personal))
            return;

        var tabs = _window.CluesContainer;
        var scroll = personal.Scroll;

        Control? selected = null;
        if (tabs.ChildCount > 0 && tabs.CurrentTab >= 0 && tabs.CurrentTab < tabs.ChildCount)
            selected = tabs.GetChild(tabs.CurrentTab);

        if (!hasPersonal)
        {
            if (scroll.Parent == tabs)
            {
                tabs.RemoveChild(scroll);
                RestoreSelection(tabs, selected == scroll ? null : selected);
            }

            return;
        }

        if (scroll.Parent == tabs && tabs.GetChild(0) == scroll)
            return;

        var others = tabs.Children.Where(c => c != scroll).ToList();

        foreach (var child in tabs.Children.ToList())
        {
            tabs.RemoveChild(child);
        }

        tabs.AddChild(scroll);

        foreach (var other in others)
        {
            tabs.AddChild(other);
        }

        RestoreSelection(tabs, selected);
    }

    private static void RestoreSelection(TabContainer tabs, Control? selected)
    {
        if (tabs.ChildCount == 0)
            return;

        var index = selected != null ? tabs.Children.ToList().IndexOf(selected) : -1;
        tabs.CurrentTab = index >= 0 ? index : 0;
    }

    private void SetProgressLabelWithGradient(Label? label, int current, int total)
    {
        if (label == null)
            return;

        label.Text = Loc.GetString("rmc-ui-intel-progress", ("current", current), ("total", total));

        if (total <= 0)
            return;

        float ratio = Math.Clamp((float)current / total, 0f, 1f);

        Color targetColor;
        if (ratio <= 0.5f)
        {
            float subRatio = ratio / 0.5f;
            targetColor = Color.InterpolateBetween(Color.FromHex("#FF4D4D"), Color.FromHex("#FFD700"), subRatio);
        }
        else
        {
            float subRatio = (ratio - 0.5f) / 0.5f;
            targetColor = Color.InterpolateBetween(Color.FromHex("#FFD700"), Color.FromHex("#4CD137"), subRatio);
        }

        label.FontColorOverride = targetColor;
    }

    private void SetStatusLabelColor(Label? label, bool isOnline)
    {
        if (label == null)
            return;

        label.Text = Loc.GetString("rmc-ui-intel-colony-status", ("online", isOnline));
        label.FontColorOverride = isOnline ? Color.FromHex("#4CD137") : Color.FromHex("#FF4D4D");
    }

    private void OnSearchChanged(LineEdit.LineEditEventArgs args)
    {
        ApplyFilter(args.Text.Trim());
    }

    private void OnHideAreasPressed(BaseButton.ButtonEventArgs _)
    {
        _hideAreas = !_hideAreas;
        UpdateHideAreasButton();
        ApplyAreaVisibility();
    }

    private void UpdateHideAreasButton()
    {
        if (_window?.HideAreasButton == null)
            return;

        _window.HideAreasButton.Text = Loc.GetString(_hideAreas
            ? "rmc-ui-intel-show-areas"
            : "rmc-ui-intel-hide-areas");
    }

    private void ApplyFilter(string query)
    {
        foreach ((string plainClue, Control row, Control? _) in _allClueRows)
        {
            var visible = string.IsNullOrEmpty(query) ||
                          plainClue.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
            row.Visible = visible;
        }
    }

    private void ApplyAreaVisibility()
    {
        foreach ((string _, Control _, Control? areaLabel) in _allClueRows)
        {
            if (areaLabel != null)
                areaLabel.Visible = !_hideAreas;
        }
    }

    private static string StripMarkup(string text)
    {
        var result = new System.Text.StringBuilder(text.Length);
        var i = 0;
        while (i < text.Length)
        {
            if (text[i] == '[')
            {
                var end = text.IndexOf(']', i);
                if (end >= 0)
                {
                    i = end + 1;
                    continue;
                }
            }
            result.Append(text[i]);
            i++;
        }
        return result.ToString();
    }

    private void PopulateChemicalsTab(IntelTechTree tree)
    {
        if (_window is not { IsOpen: true })
            return;

        _window.ChemicalsContainer.DisposeAllChildren();

        if (tree.Chemicals.Count == 0)
        {
            _window.ChemicalsContainer.AddChild(new RichTextLabel
            {
                Text = Loc.GetString("rmc-intel-chemicals-pending-empty"),
            });
            return;
        }

        foreach (var (id, name) in tree.Chemicals.OrderBy(c => c.Value.ToLowerInvariant()))
        {
            var analyzed = tree.AnalyzedChemicals.Contains(id);
            _window.ChemicalsContainer.AddChild(new Label
            {
                Text = $"{(analyzed ? "✔" : "☐")} {name}",
                FontColorOverride = analyzed ? RMCMachineUiStyle.GoodColor : null,
                Margin = new Thickness(2, 1, 2, 1),
            });
        }
    }

    private void UpdateClueTab(string category, IEnumerable<string> clues)
    {
        if (_window is not { IsOpen: true })
            return;

        var cluesArray = clues.ToList();
        var tabTitle = $"{Loc.GetString(category)} ({cluesArray.Count})";

        if (!_clueTabs.TryGetValue(category, out var tab))
        {
            var scroll = new ScrollContainer
        {
            HScrollEnabled = false,
            VScrollEnabled = true,
        };

        var container = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            Margin = new Thickness(4),
        };

           scroll.AddChild(container);
           if (category != PersonalCategory)
               _window.CluesContainer.AddChild(scroll);

           TabContainer.SetTabTitle(scroll, tabTitle);

           tab = (scroll, container);
           _clueTabs[category] = tab;
        }
        else
        {
            TabContainer.SetTabTitle(tab.Scroll, tabTitle);
        }

        tab.Container.RemoveAllChildren();

        var sortedClues = cluesArray.OrderBy(c => StripMarkup(c).ToLowerInvariant());

        int index = 0;
        foreach (var clue in sortedClues)
        {
            var (row, areaLabel) = BuildClueRow(clue, index % 2 == 1);
            tab.Container.AddChild(row);
            _allClueRows.Add((StripMarkup(clue), row, areaLabel));
            index++;
        }
    }

    private static (Control Row, Control? AreaLabel) BuildClueRow(string clue, bool isAlternate)
    {
        var row = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            Margin = new Thickness(2, 1, 2, 1),
            HorizontalExpand = true,
        };

        var separator = $" {Loc.GetString("rmc-ui-intel-clue-area-preposition")} ";
        var splitIndex = clue.IndexOf(separator, StringComparison.OrdinalIgnoreCase);

        if (splitIndex < 0)
        {
            row.AddChild(new RichTextLabel
            {
                Text = clue,
                StyleClasses = { "Label" },
            });

            var panel = new PanelContainer
            {
                HorizontalExpand = true,
            };
            panel.PanelOverride = new StyleBoxFlat
            {
                BackgroundColor = isAlternate ? Color.FromHex("#232328") : Color.FromHex("#2A2A30")
            };
            panel.AddChild(row);

            return (panel, null);
        }

        var itemPart = clue[..splitIndex].TrimEnd('.');
        var areaPart = clue[(splitIndex + separator.Length)..].TrimEnd('.');

        row.AddChild(new RichTextLabel
        {
            Text = itemPart,
            StyleClasses = { "Label" },
        });

        row.AddChild(new Control
        {
            HorizontalExpand = true,
        });

        var areaLabel = new RichTextLabel
        {
            Text = areaPart,
            StyleClasses = { "Label" },
        };

        row.AddChild(areaLabel);

        var outerPanel = new PanelContainer
        {
            HorizontalExpand = true,
        };
        outerPanel.PanelOverride = new StyleBoxFlat
        {
            BackgroundColor = isAlternate ? Color.FromHex("#232328") : Color.FromHex("#2A2A30")
        };
        outerPanel.AddChild(row);

        return (outerPanel, areaLabel);
    }
}
