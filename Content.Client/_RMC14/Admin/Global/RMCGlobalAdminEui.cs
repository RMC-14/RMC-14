using System.Linq;
using Content.Client.Administration.UI.CustomControls;
using Content.Client.Eui;
using Content.Client._RMC14.TacticalMap;
using Content.Shared._RMC14.Admin;
using Content.Shared._RMC14.Marines.Squads;
using Content.Shared._RMC14.TacticalMap;
using Content.Shared._RMC14.Xenonids;
using Content.Shared.Eui;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;
using static Robust.Client.UserInterface.Controls.BaseButton;
using static Robust.Client.UserInterface.Controls.BoxContainer;

namespace Content.Client._RMC14.Admin.Global;

public sealed partial class RMCGlobalAdminEui : BaseEui
{
    [Dependency] private IComponentFactory _compFactory = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    private RMCGlobalAdminWindow _window = default!;

    public override void Opened()
    {
        _window = new RMCGlobalAdminWindow();

        TabContainer.SetTabTitle(_window.CVarsTab, "CVars");
        TabContainer.SetTabTitle(_window.MarinesTab, Loc.GetString("rmc-admin-ui-tab-marines"));
        TabContainer.SetTabTitle(_window.XenosTab, Loc.GetString("rmc-admin-ui-tab-xenos"));
        TabContainer.SetTabTitle(_window.TacticalMapTab, Loc.GetString("rmc-admin-ui-tab-tactical-map"));
        TabContainer.SetTabTitle(_window.FactionsTab, Loc.GetString("rmc-admin-ui-tab-factions"));

        _window.RefreshButton.OnPressed += OnRefresh;
        _window.OpenCentered();
    }

    public override void HandleState(EuiStateBase state)
    {
        if (state is not RMCAdminEuiState s)
            return;

        _window.CVars.RemoveAllChildren();
        _window.Squads.RemoveAllChildren();
        _window.XenoTiers.RemoveAllChildren();
        _window.TacticalMapHistory.RemoveAllChildren();
        _window.Factions.RemoveAllChildren();

        foreach (var cVar in _config.GetRegisteredCVars())
        {
            if (!cVar.StartsWith("rmc.") || cVar.Contains("play_voicelines_"))
                continue;

            _window.CVars.AddChild(new BoxContainer
            {
                Orientation = LayoutOrientation.Vertical,
                Children =
                {
                    new HSeparator
                    {
                        Color = Color.FromHex("#4972A1"),
                        Margin = new Thickness(0, 10),
                    },
                    new Label { Text = cVar, MinWidth = 50 },
                    new Label { Text = _config.GetCVar(cVar).ToString() },
                },
            });
        }

        foreach (var squad in s.Squads)
        {
            var squadRow = new RMCSquadRow
            {
                HorizontalExpand = true,
                Margin = new Thickness(0, 0, 0, 10),
            };

            squadRow.AddToSquadButton.Visible = false;

            var squadName = string.Empty;
            var color = Color.White;
            if (_prototypes.TryIndex(squad.Id, out var squadPrototype))
            {
                squadName = squadPrototype.Name;

                if (squadPrototype.TryComp(out SquadTeamComponent? squadComp, _compFactory))
                    color = squadComp.Color;
            }

            squadRow.CreateSquadButton(
                squad.Exists,
                () => SendMessage(new RMCAdminCreateSquadMsg(squad.Id)),
                squad.Members,
                squadName,
                color
            );

            _window.Squads.AddChild(squadRow);
        }

        _window.MarinesLabel.Text = Loc.GetString("rmc-admin-ui-marines-alive", ("count", s.Marines));

        var xenoTiers = new Dictionary<int, int>();
        foreach (var entity in _prototypes.EnumeratePrototypes<EntityPrototype>())
        {
            if (entity.Abstract || !entity.TryComp(out XenoComponent? xeno, _compFactory))
                continue;

            xenoTiers.GetOrNew(xeno.Tier);
        }

        foreach (var xeno in s.Xenos)
        {
            if (_prototypes.TryIndex(xeno.Proto, out var xenoProto) &&
                xenoProto.TryComp(out XenoComponent? xenoComp, _compFactory))
            {
                xenoTiers[xenoComp.Tier] = xenoTiers.GetOrNew(xenoComp.Tier) + 1;
            }
        }

        foreach (var (tier, amount) in xenoTiers.OrderBy(x => x.Key))
        {
            _window.XenoTiers.AddChild(new Label { Text = Loc.GetString("rmc-admin-ui-xeno-tier", ("tier", tier), ("amount", amount)) });
            _window.XenoTiers.AddChild(new HSeparator
            {
                Color = Color.FromHex("#4972A1"),
                Margin = new Thickness(0, 10),
            });
        }

        _window.XenosLabel.Text = Loc.GetString("rmc-admin-ui-xenos-alive", ("count", s.Xenos.Count));

        foreach (var (guid, actor, round) in s.TacticalMapHistory)
        {
            var lines = new Button { Text = Loc.GetString("rmc-admin-ui-tacmap-round", ("round", round), ("actor", actor)) };
            lines.OnPressed += _ => SendMessage(new RMCAdminRequestTacticalMapHistory(guid));
            _window.TacticalMapHistory.AddChild(lines);
        }

        if (s.TacticalMapLines is not { } history)
        {
            _window.TacticalMapLabel.Text = Loc.GetString("rmc-admin-ui-tacmap-selected-none");
            _window.TacticalMap.SetBaseMap(null);
            _window.TacticalMap.SetLayers(Array.Empty<TacticalMapCanvasLayer>());
        }
        else
        {
            EntityUid? map = _entities.TryGetEntity(history.Map, out var mapUid) &&
                             _entities.HasComponent<TacticalMapComponent>(mapUid)
                ? mapUid
                : null;

            _window.TacticalMapLabel.Text = map == null
                ? Loc.GetString("rmc-admin-ui-tacmap-selected-missing", ("round", history.RoundId), ("actor", history.Actor))
                : Loc.GetString("rmc-admin-ui-tacmap-selected", ("round", history.RoundId), ("actor", history.Actor));

            _window.TacticalMap.SetBaseMap(map);
            _window.TacticalMap.SetLayers(new[]
            {
                new TacticalMapCanvasLayer
                {
                    Name = history.Actor,
                    Strokes = history.Strokes,
                    Labels = history.Labels,
                },
            });
        }

        foreach (var (left, value) in s.Factions)
        {
            var factionBox = new BoxContainer()
            {
                Orientation = LayoutOrientation.Vertical,
            };
            factionBox.AddChild(new Label { Text = $"{left}:", MinWidth = 50 });

            foreach (var right in s.Factions.Keys)
            {
                if (left == right)
                    continue;

                var innerBox = new BoxContainer()
                {
                    Orientation = LayoutOrientation.Horizontal,
                };

                var group = new ButtonGroup();
                var friendly = new Button()
                {
                    Text = "+",
                    ToggleMode = true,
                    Pressed = value.Friendly.Contains(right),
                    Group = group,
                };
                friendly.OnPressed += _ =>
                {
                    SendMessage(new RMCAdminFactionMsg(RMCAdminFactionMsgType.Friendly, left, right));
                };
                innerBox.AddChild(friendly);

                var neutral = new Button()
                {
                    Text = "=",
                    ToggleMode = true,
                    Pressed = !(value.Friendly.Contains(right) || value.Hostile.Contains(right)),
                    Group = group,
                };
                neutral.OnPressed += _ =>
                {
                    SendMessage(new RMCAdminFactionMsg(RMCAdminFactionMsgType.Neutral, left, right));
                };
                innerBox.AddChild(neutral);

                var hostile = new Button()
                {
                    Text = "-",
                    ToggleMode = true,
                    Pressed = value.Hostile.Contains(right),
                    Group = group,
                };
                hostile.OnPressed += _ =>
                {
                    SendMessage(new RMCAdminFactionMsg(RMCAdminFactionMsgType.Hostile, left, right));
                };
                innerBox.AddChild(hostile);

                innerBox.AddChild(new Label { Text = $"{right}", MinWidth = 50 });
                factionBox.AddChild(innerBox);
            }

            factionBox.AddChild(new HSeparator
            {
                Color = Color.FromHex("#4972A1"),
                Margin = new Thickness(0, 10),
            });
            _window.Factions.AddChild(factionBox);
        }
    }

    private void OnRefresh(ButtonEventArgs args)
    {
        SendMessage(new RMCAdminRefresh());
    }
}
