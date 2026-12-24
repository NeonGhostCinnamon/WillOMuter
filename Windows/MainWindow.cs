using System.Collections.Generic;
using System.Linq;
using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Dalamud.Utility;

namespace WillOMuter.Windows;

/// <summary>
/// Will-o-Muter's window, in the same style as Will-o-Patchwisp: no title bar (drag the header),
/// round header buttons with a pink outline, light/dark theme, glass cards and a compact minimized bar.
/// </summary>
public sealed class MainWindow : Window
{
    private const string GitHubUrl = "https://github.com/NeonGhostCinnamon/WillOMuter";

    private readonly Plugin plugin;
    private bool miniButtonHovered;
    private readonly TitleSparkle titleSparkle = new();
    private readonly NavHighlight navHighlight = new();
    private Configuration Config => plugin.Configuration;

    private static float S(float v) => v * ImGuiHelpers.GlobalScale;

    private static readonly WindowSizeConstraints NormalConstraints = new()
    {
        MinimumSize = new Vector2(440, 300),
        MaximumSize = new Vector2(float.MaxValue, float.MaxValue),
    };

    // dragging / minimizing (same approach as Will-o-Patchwisp)
    private bool dragging;
    private Vector2 dragOffset;
    private bool minimized;
    private Vector2 restoreSize;
    private Vector2? sizeOnce;
    private bool resetSizeCondition;
    private bool pushedMiniStyle;
    private Vector2 miniSize = new(260, 34);

    public MainWindow(Plugin plugin)
        : base($"Will-o-Muter##{Plugin.Id}Main", ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse)
    {
        this.plugin = plugin;
        Size = new Vector2(540, 640);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = NormalConstraints;
        RespectCloseHotkey = false;
    }

    // ---------------------------------------------------------------- window frame

    public override void PreDraw()
    {
        Theme.Mode = Config.ThemeChoice;

        if (dragging && !ImGui.IsMouseDown(ImGuiMouseButton.Left))
            dragging = false;
        if (dragging)
        {
            Position = ImGui.GetIO().MousePos - dragOffset;
            PositionCondition = ImGuiCond.Always;
        }
        else
        {
            Position = null;
        }

        if (resetSizeCondition)
        {
            SizeCondition = ImGuiCond.FirstUseEver;
            resetSizeCondition = false;
        }
        if (sizeOnce is { } once)
        {
            Size = once;
            SizeCondition = ImGuiCond.Always;
            sizeOnce = null;
            resetSizeCondition = !minimized;
        }

        Theme.SquareWindow = minimized;
        Theme.Push();

        if (minimized)
        {
            var padding = new Vector2(S(10), S(6));
            ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, padding);
            ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, (ImGui.GetFrameHeight() + padding.Y * 2) / 2f);
            ImGui.PushStyleVar(ImGuiStyleVar.WindowMinSize, new Vector2(1, 1));
            pushedMiniStyle = true;
        }
    }

    public override void PostDraw()
    {
        if (pushedMiniStyle)
        {
            ImGui.PopStyleVar(3);
            pushedMiniStyle = false;
        }
        Theme.Pop();
    }

    private void SetMinimized(bool value)
    {
        if (minimized == value)
            return;

        var scale = ImGuiHelpers.GlobalScale;
        if (value)
        {
            restoreSize = ImGui.GetWindowSize();
            minimized = true;
            Flags |= ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse;
            SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(1, 1), MaximumSize = new Vector2(float.MaxValue, float.MaxValue) };
            sizeOnce = miniSize / scale;
        }
        else
        {
            minimized = false;
            Flags &= ~(ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
            SizeConstraints = NormalConstraints;
            sizeOnce = restoreSize / scale;
        }
    }

    public override void Draw()
    {
        Seasons.Decorate();
        if (minimized)
        {
            DrawMiniBar();
            // Width is free; height stays exactly the bar's height. Skipped if the bar was just expanded.
            if (minimized)
            {
                var barSize = miniSize / ImGuiHelpers.GlobalScale;
                SizeConstraints = new WindowSizeConstraints { MinimumSize = barSize, MaximumSize = new Vector2(float.MaxValue, barSize.Y) };
            }
            return;
        }

        DrawHeader();
        Theme.AccentBar();
        ImGuiHelpers.ScaledDummy(2f);

        var footerH = ImGui.GetFrameHeight() + S(14);
        DrawTabs(Math.Max(S(200), ImGui.GetContentRegionAvail().Y - footerH));
        DrawFooter();
        fileDialog.Draw();
    }

    // ---------------------------------------------------------------- nav rail and pages

    /// <summary>The page picked in the nav rail.</summary>
    private string mainTab = "Crowd";

    private static readonly (string Key, string Label)[] NavPages =
    {
        ("Crowd", "Crowd"), ("People", "People"), ("Emotes", "Emotes"), ("Minions", "Minions"), ("List", "Lists"),
    };

    /// <summary>Left: the nav rail (pages and Settings). Right: the open page, with the quick access card on top.</summary>
    private void DrawTabs(float height)
    {
        var navWidth = S(124);
        using (ImRaii.PushColor(ImGuiCol.ChildBg, Theme.SidebarBg))
        using (ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, new Vector2(S(4), S(6))))
        using (ImRaii.PushStyle(ImGuiStyleVar.ChildRounding, Theme.R(3)))
        using (ImRaii.PushStyle(ImGuiStyleVar.ChildBorderSize, 0f))
        using (ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, new Vector2(0, S(2))))
        using (var nav = ImRaii.Child("##nav", new Vector2(navWidth, height), false,
            ImGuiWindowFlags.AlwaysUseWindowPadding | ImGuiWindowFlags.NoScrollbar))
        {
            if (nav.Success)
            {
                foreach (var (key, label) in NavPages)
                    if (NavRow(key, label))
                        mainTab = key;

                ImGuiHelpers.ScaledDummy(4f);
                Theme.AccentBar();
                ImGuiHelpers.ScaledDummy(2f);
                if (NavRow("Settings", "Settings"))
                    mainTab = "Settings";
            }
        }

        ImGui.SameLine(0, S(8));
        // No scrollbar unless it is needed: the mouse wheel still scrolls if a page is taller than the window.
        using var body = ImRaii.Child("##page", new Vector2(0, height), false, ImGuiWindowFlags.NoScrollbar);
        if (!body.Success)
            return;

        DrawQuickAccess();
        ImGuiHelpers.ScaledDummy(2f);
        if (selectPeopleTab)
        {
            mainTab = "People";
            selectPeopleTab = false;
        }

        OffNote();
        switch (mainTab)
        {
            case "People": DrawPeopleCard(); break;
            case "Emotes": DrawEmotesCard(); break;
            case "Minions": DrawMinionsCard(); break;
            case "List": DrawListTab(); break;
            case "Settings":
                DrawServerBarCard();
                DrawImportExportCard();
                break;
            default:
                DrawAmbientCard();
                DrawRacesCard();
                break;
        }
    }

    /// <summary>One row of the nav rail: flat, with a pink bar and a soft pink wash on the open page.</summary>
    private bool NavRow(string key, string label)
    {
        var h = MathF.Round(ImGui.GetFontSize() * 1.8f);
        var w = ImGui.GetContentRegionAvail().X;
        var pos = ImGui.GetCursorScreenPos();
        var clicked = ImGui.InvisibleButton("##nav" + key, new Vector2(w, h));
        var hovered = ImGui.IsItemHovered();
        var on = key == mainTab;
        var dl = ImGui.GetWindowDrawList();
        var max = pos + new Vector2(w, h);
        // The label's size, so the sparkles can stay off the text.
        float labelW, labelH;
        using (plugin.TitleFont.Available ? plugin.TitleFont.Push() : null)
        {
            ImGui.SetWindowFontScale(0.55f);
            labelW = ImGui.CalcTextSize(label).X;
            labelH = ImGui.GetTextLineHeight();
            ImGui.SetWindowFontScale(1f);
        }
        navHighlight.Row(dl, key, on, pos, w, h, S(10), labelW, labelH);
        if (!on && hovered)
            dl.AddRectFilled(pos, max, ImGui.GetColorU32(Theme.GlassHover), Theme.R(2));
        // The label uses the pink heading font, like the day headings.
        using (plugin.TitleFont.Available ? plugin.TitleFont.Push() : null)
        {
            ImGui.SetWindowFontScale(0.55f);
            var lineH = ImGui.GetTextLineHeight();
            ImGui.SetCursorScreenPos(new Vector2(pos.X + S(10), pos.Y + (h - lineH) / 2f));
            ImGui.TextColored(Theme.Pink, label);
            ImGui.SetWindowFontScale(1f);
        }
        if (hovered)
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
        return clicked;
    }

    // ---------------------------------------------------------------- header

    private void DrawHeader()
    {
        var d = S(28);
        var gap = S(6);
        var buttonsW = d * 3 + gap * 2;

        var top = ImGui.GetCursorPos();
        var topScreen = ImGui.GetCursorScreenPos();
        Theme.Heading(plugin.TitleFont, buttonsW + S(8), ("Will-", false), ("o", true), ("-Muter", false));
        var headingH = ImGui.GetItemRectSize().Y;
        var after = ImGui.GetCursorPos();

        var y = top.Y + Math.Max(0, (headingH - d) / 2f);
        var right = ImGui.GetWindowContentRegionMax().X;

        ImGui.SetCursorPos(new Vector2(right - d * 2 - gap, y));
        if (Theme.IconCircle("##min", FontAwesomeIcon.Minus, Theme.Text, d))
            SetMinimized(true);
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Minimize");

        ImGui.SetCursorPos(new Vector2(right - buttonsW, y));
        var mode = Config.ThemeChoice;
        if (Theme.ThemeButton("##theme", ref mode, d))
        {
            Config.ThemeChoice = mode;
            plugin.Save();
        }

        ImGui.SetCursorPos(new Vector2(right - d, y));
        if (Theme.IconCircle("##close", FontAwesomeIcon.Times, Theme.Text, d))
            IsOpen = false;
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Close");

        // header = title bar: drag to move, double-click to minimize
        var winPos = ImGui.GetWindowPos();
        var headerMax = new Vector2(winPos.X + right - buttonsW - gap, topScreen.Y + Math.Max(headingH, d));
        var overHeader = ImGui.IsWindowHovered() && !ImGui.IsAnyItemHovered() && ImGui.IsMouseHoveringRect(winPos, headerMax);
        if (overHeader)
        {
            ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeAll);
            if (ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left))
            {
                SetMinimized(true);
                dragging = false;
            }
            else if (ImGui.IsMouseClicked(ImGuiMouseButton.Left))
            {
                dragging = true;
                dragOffset = ImGui.GetIO().MousePos - winPos;
            }
        }

        titleSparkle.Update(ImGui.GetWindowDrawList(), winPos, headerMax, overHeader);
        ImGui.SetCursorPos(new Vector2(after.X, Math.Max(after.Y, top.Y + d)));
        ImGui.Dummy(Vector2.Zero);
    }

    // ---------------------------------------------------------------- minimized bar

    private void DrawMiniBar()
    {
        var style = ImGui.GetStyle();
        var d = ImGui.GetFrameHeight();
        var winPos = ImGui.GetWindowPos();
        var end = Vector2.Zero;
        var cardStart = Vector2.Zero;
        miniButtonHovered = false;
        // The bar sits on the same glass card as the full window.
        Theme.CardRadius = 8f; // 8px corners on the minimized bar
        Theme.CardFillOverride = Theme.Background with { W = 0.95f };
        Theme.Card("mini", () =>
        {
            var start = ImGui.GetCursorScreenPos();
            cardStart = start;

            ImGui.AlignTextToFramePadding();
            using (plugin.TitleFont.Available ? plugin.TitleFont.Push() : null)
            {
                ImGui.SetWindowFontScale(0.6f);
                ImGui.TextColored(Theme.Text, "Will-");
                ImGui.SameLine(0, 0);
                ImGui.TextColored(Theme.BrandPink, "o");
                ImGui.SameLine(0, 0);
                ImGui.TextColored(Theme.Text, "-Muter");
                ImGui.SetWindowFontScale(1f);
            }

            // status pill
            var (label, on) = StatusText();
            ImGui.SameLine(0, S(10));
            var pillY = start.Y + (d - (ImGui.GetTextLineHeight() + S(2))) / 2f;
            ImGui.SetCursorScreenPos(new Vector2(ImGui.GetCursorScreenPos().X, pillY));
            Theme.Pill(label, on ? Theme.Pink : new Vector4(0.55f, 0.55f, 0.62f, 1f));
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip($"{Plugin.LastCount} players nearby");

            ImGui.SameLine(0, S(10));
            ImGui.SetCursorScreenPos(new Vector2(ImGui.GetCursorScreenPos().X, start.Y));
            if (Theme.IconCircle("##expand", FontAwesomeIcon.ChevronDown, Theme.Text, d))
                SetMinimized(false);
            miniButtonHovered |= ImGui.IsItemHovered();
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip("Expand");
            ImGui.SameLine(0, S(4));
            if (Theme.IconCircle("##close", FontAwesomeIcon.Times, Theme.Text, d))
                IsOpen = false;
            miniButtonHovered |= ImGui.IsItemHovered();
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip("Close");


            end = ImGui.GetItemRectMax();
        });
        Theme.CardRadius = 3f;
        Theme.CardFillOverride = null;
        // The pink resize corner, drawn inside the card's bottom-right corner.
        var gripEnd = new Vector2(Theme.CardInnerRight + S(10), cardStart.Y + Theme.LastCardHeight);
        var gripInset = S(4);
        var gripSize = S(9);
        ImGui.GetWindowDrawList().AddTriangleFilled(
            new Vector2(gripEnd.X - gripInset - gripSize, gripEnd.Y - gripInset),
            new Vector2(gripEnd.X - gripInset, gripEnd.Y - gripInset),
            new Vector2(gripEnd.X - gripInset, gripEnd.Y - gripInset - gripSize),
            ImGui.GetColorU32(Theme.Pink));
        miniSize = new Vector2(end.X - winPos.X, end.Y - winPos.Y) + style.WindowPadding + new Vector2(S(10), S(7));

        var gripHovered = ImGui.IsMouseHoveringRect(winPos + ImGui.GetWindowSize() - new Vector2(S(16), S(16)), winPos + ImGui.GetWindowSize());
        if (ImGui.IsWindowHovered() && !miniButtonHovered && !gripHovered)
        {
            if (ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left))
            {
                SetMinimized(false);
                dragging = false;
            }
            else if (ImGui.IsMouseClicked(ImGuiMouseButton.Left))
            {
                dragging = true;
                dragOffset = ImGui.GetIO().MousePos - winPos;
            }
        }
    }

    private (string Label, bool On) StatusText()
        => !Config.Enabled || !Config.AllEnabled ? ("Off", false) : Config.IsMuted ? ("Muted", true) : ("Unmuted", false);

    // ---------------------------------------------------------------- quick access

    private bool selectPeopleTab;
    private bool showWhiteList;
    private bool colorDirty;
    private readonly HashSet<string> openPeople = new(); // MuteList people whose options are folded out

    private void ToggleOpen(string key)
    {
        if (!openPeople.Remove(key))
            openPeople.Add(key);
    }

    /// <summary>Above the tabs: mute your target, jump to the MuteList or WhiteList, and whether it's muting now.</summary>
    private void DrawQuickAccess()
    {
        var ind = plugin.Individual;
        Theme.Card("quick", () =>
        {
            var spacing = ImGui.GetStyle().ItemSpacing.X;
            var d = ImGui.GetFrameHeight();
            var all = Config.AllEnabled;
            var power = Switch("##all", all);
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip(all ? "On. Click to turn everything in Will-o-Muter off\n(crowd, people, races, emotes and the server info bar)." : "Will-o-Muter is off. Click to turn everything back on.");
            if (power)
            {
                Config.AllEnabled = !all;
                plugin.Save();
                ind.Refresh();
            }
            ImGui.SameLine();

            var pillW = Theme.StatusBadgeWidth(FontAwesomeIcon.VolumeUp, "Unmuted");
            var rowAvail = Theme.CardInnerRight - ImGui.GetCursorScreenPos().X;
            var pillInline = (rowAvail - spacing * 2 - pillW) / 2f >= S(84);
            var w = pillInline ? (rowAvail - spacing * 2 - pillW) / 2f : (rowAvail - spacing) / 2f;
            // The target is a player (goes on the MuteList) or one of your minions (picked on the Minions list).
            var target = Plugin.Targets.Target as Dalamud.Game.ClientState.Objects.SubKinds.IPlayerCharacter;
            var minion = Individual.TargetedMinion();
            var onList = target != null ? ind.Find(target.Name.TextValue, target.HomeWorld.RowId) : null;
            var minionPicked = minion != null && ind.IsMinionPicked(minion);
            var muted = onList != null || minionPicked;
            using (ImRaii.Disabled(target == null && minion == null))
            {
                if (Theme.Button(muted ? "Unmute target" : "Mute target", new Vector2(w, 0)))
                {
                    if (minion != null) ind.ToggleMinion(minion);
                    else if (onList != null) ind.Remove(onList);
                    else ind.Add(target!.Name.TextValue, target.HomeWorld.RowId, target.HomeWorld.ValueNullable?.Name.ExtractText() ?? string.Empty);
                }
            }
            if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                ImGui.SetTooltip(minion != null
                    ? minionPicked ? $"Take {minion.Name.TextValue} off the minions being muted." : $"Mute {minion.Name.TextValue} (minion)."
                    : target == null ? "Target a player or a minion first." : onList != null ? $"Take {target.Name.TextValue} off the MuteList." : $"Add {target.Name.TextValue} to the MuteList.");
            ImGui.SameLine();
            if (OutlineButton("Lists", w))
                OpenList(listTab);

            // Whether the ambient sounds are muted right now (just shows it; the switch in the Crowd card turns it on and off).
            var (stateLabel, stateOn) = StatusText();
            var stateIcon = !Config.Enabled || !Config.AllEnabled ? FontAwesomeIcon.PowerOff : stateOn ? FontAwesomeIcon.VolumeMute : FontAwesomeIcon.VolumeUp;
            if (pillInline)
                ImGui.SameLine();
            var pillPos = ImGui.GetCursorScreenPos();
            var shown = Theme.StatusBadgeWidth(stateIcon, stateLabel);
            ImGui.SetCursorScreenPos(pillPos + new Vector2(Math.Max(0, (pillW - shown) / 2f), 0));
            Theme.StatusBadge(stateIcon, stateLabel, stateOn, ImGui.GetFrameHeight());
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip($"{Plugin.LastCount} players nearby. Ambient sounds mute at {Config.MuteAtPlayers}.");
        });
    }

    /// <summary>Shown at the top of every tab while everything is turned off.</summary>
    private void OffNote()
    {
        if (Config.AllEnabled)
            return;
        Theme.Wrapped("Will-o-Muter is off. Turn it back on with the power button at the top.", Theme.Amber);
        ImGuiHelpers.ScaledDummy(2f);
    }

    /// <summary>Rounded button with a pink outline (not filled).</summary>
    private static bool OutlineButton(string label, float width)
        => Theme.Btn(label, new Vector2(width, 0));

    // ---------------------------------------------------------------- crowd tab: ambient sounds

    /// <summary>One card: on/off and status, the nearby count, and the mute conditions.</summary>
    private void DrawAmbientCard()
    {
        Theme.Card("ambient", () =>
        {
            var left = Theme.CardInnerLeft;
            var right = Theme.CardInnerRight;
            var top = ImGui.GetCursorScreenPos().Y;

            // Title, with the crowd on/off button and the status badge on the right.
            var open = Theme.CardHeader(plugin.TitleFont, "Crowd", Config.CollapsedCards, plugin.Save, $"{Plugin.LastCount} / {Config.MuteAtPlayers}");
            var (label, on) = StatusText();
            var icon = !Config.Enabled ? FontAwesomeIcon.PowerOff : on ? FontAwesomeIcon.VolumeMute : FontAwesomeIcon.VolumeUp;
            var h = ImGui.GetFrameHeight() + S(4);
            var gap = S(8);
            var sw = ImGui.GetFrameHeight() * 0.8f * 1.9f;
            var badgeW = Theme.StatusBadgeWidth(icon, label);
            var bw = badgeW + gap + sw;
            var after = ImGui.GetCursorScreenPos();
            var rowPos = new Vector2(Theme.CardTitleRight - bw, top + Math.Min(0, (Theme.CardTitleHeight - h) / 2f));
            ImGui.SetCursorScreenPos(rowPos);
            Theme.StatusBadge(icon, label, on, h);
            ImGui.SetCursorScreenPos(new Vector2(rowPos.X + badgeW + gap, rowPos.Y));
            DrawPowerSwitch(h);
            ImGui.SetCursorScreenPos(new Vector2(left, Math.Max(after.Y, top + h + S(2))));
            if (!open)
                return;

            // "1 / 10" and a short line next to it.
            var count = Plugin.LastCount;
            var rowTop = ImGui.GetCursorScreenPos().Y;
            using (plugin.TitleFont.Available ? plugin.TitleFont.Push() : null)
            {
                ImGui.SetWindowFontScale(0.75f);
                ImGui.TextColored(count >= Config.MuteAtPlayers ? Theme.AccentText : Theme.Text, count.ToString());
                ImGui.SameLine(0, S(5));
                ImGui.TextColored(Theme.AccentText, "/");
                ImGui.SameLine(0, S(5));
                ImGui.TextColored(Theme.Muted, Config.MuteAtPlayers.ToString());
                ImGui.SetWindowFontScale(1f);
            }
            var numBottom = ImGui.GetItemRectMax().Y;
            ImGui.SameLine(0, S(10));
            var where = Config.Radius > 0 ? $"within {Config.Radius:0} yalms" : "around you";
            var line = $"nearby players {where} · ambient sounds mute at {Config.MuteAtPlayers}";
            ImGui.SetCursorScreenPos(new Vector2(ImGui.GetCursorScreenPos().X, rowTop + Math.Max(0, (numBottom - rowTop - ImGui.GetTextLineHeight()) / 2f)));
            ImGui.BeginGroup();
            using (ImRaii.TextWrapPos(ImGui.GetCursorPosX() + (right - ImGui.GetCursorScreenPos().X)))
                ImGui.TextColored(Theme.Muted, line);
            ImGui.EndGroup();
            ImGui.SetCursorScreenPos(new Vector2(left, Math.Max(numBottom, ImGui.GetItemRectMax().Y) + S(4)));

            // The four settings, half width, two by two.
            var colGap = S(14);
            var half = (Theme.CardInnerWidth - colGap) / 2f;
            var rowStart = ImGui.GetCursorScreenPos();

            ImGui.BeginGroup();
            var mute = Config.MuteAtPlayers;
            if (IntSlider("Mute when at least", "##mute", ref mute, 1, 100, "%d players", half,
                    "Mute the ambient sounds once this many players are around you."))
                Config.MuteAtPlayers = mute;
            var radius = Config.Radius;
            if (FloatSlider("Radius", "##radius", ref radius, 5, 100, 1f, "%.0f yalms", half,
                    "Only count players within this distance."))
                Config.Radius = radius;
            ImGui.EndGroup();
            var leftBottom = ImGui.GetItemRectMax().Y;

            ImGui.SetCursorScreenPos(new Vector2(left + half + colGap, rowStart.Y));
            ImGui.BeginGroup();
            var margin = Config.UnmuteMargin;
            if (IntSlider("Unmute margin", "##margin", ref margin, 0, 50, "%d players", half,
                    $"Unmute again once the crowd drops below {Math.Max(1, Config.MuteAtPlayers - margin)} players. Prevents flickering on and off."))
                Config.UnmuteMargin = margin;
            var delay = Config.UnmuteDelaySeconds;
            if (FloatSlider("Unmute delay", "##delay", ref delay, 0, 30, 0.5f, "%.1f seconds", half,
                    "How long it has to stay quiet before your volume comes back."))
                Config.UnmuteDelaySeconds = delay;
            ImGui.EndGroup();

            ImGui.SetCursorScreenPos(new Vector2(left, Math.Max(leftBottom, ImGui.GetItemRectMax().Y)));
            ImGui.Dummy(Vector2.Zero);
        });
    }

    // ---------------------------------------------------------------- crowd tab: races and genders

    private static readonly (byte Id, string Name)[] Races =
    {
        (0, "Any race"), (1, "Hyur"), (2, "Elezen"), (3, "Lalafell"), (4, "Miqo'te"),
        (5, "Roegadyn"), (6, "Au Ra"), (7, "Hrothgar"), (8, "Viera"),
    };

    private static string GenderName(int g) => g switch { 0 => "Male", 1 => "Female", _ => "Any gender" };

    private void DrawRacesCard()
    {
        Theme.Card("races", () =>
        {
            var right = Theme.CardInnerRight;
            var open = Theme.CardHeader(plugin.TitleFont, "Races and genders", Config.CollapsedCards, plugin.Save,
                Config.RaceRules.Count == 1 ? "1 rule" : $"{Config.RaceRules.Count} rules");
            var after = ImGui.GetCursorScreenPos();
            var sw = ImGui.GetFrameHeight() * 0.8f * 1.9f;
            ImGui.SetCursorScreenPos(new Vector2(Theme.CardTitleRight - sw, Theme.CardTitleTop + Math.Max(0, (Theme.CardTitleHeight - ImGui.GetFrameHeight()) / 2f)));
            if (Switch("##raceson", Config.RaceRulesEnabled))
            {
                Config.RaceRulesEnabled = !Config.RaceRulesEnabled;
                plugin.Save();
                plugin.Individual.Refresh();
            }
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip(Config.RaceRulesEnabled ? "On. Click to turn all race and gender rules off." : "Off. Click to turn the rules on.");
            ImGui.SetCursorScreenPos(after);
            if (!open)
                return;
            Theme.BrandText("Mute the sounds of everyone of a race or gender. People on your WhiteList are never muted, and neither are you.", Theme.Muted, right);

            RaceRule? remove = null;
            for (var i = 0; i < Config.RaceRules.Count; i++)
            {
                var r = Config.RaceRules[i];
                using var id = ImRaii.PushId(i);
                Divider();
                ImGui.AlignTextToFramePadding();
                if (Switch("##on", r.Enabled))
                {
                    r.Enabled = !r.Enabled;
                    plugin.Save();
                    plugin.Individual.Refresh();
                }
                ImGui.SameLine(0, S(8));
                ImGui.SetNextItemWidth(S(110));
                using (var combo = ImRaii.Combo("##race", Races.FirstOrDefault(x => x.Id == r.Race).Name ?? "Any race"))
                {
                    if (combo.Success)
                        foreach (var (rid, rname) in Races)
                            if (ImGui.Selectable(rname, r.Race == rid)) { r.Race = rid; plugin.Save(); plugin.Individual.Refresh(); }
                }
                ImGui.SameLine();
                ImGui.SetNextItemWidth(S(110));
                using (var combo = ImRaii.Combo("##gender", GenderName(r.Gender)))
                {
                    if (combo.Success)
                        foreach (var g in new[] { -1, 0, 1 })
                            if (ImGui.Selectable(GenderName(g), r.Gender == g)) { r.Gender = g; plugin.Save(); plugin.Individual.Refresh(); }
                }
                ImGui.SameLine();
                ImGui.SetCursorScreenPos(new Vector2(Math.Max(ImGui.GetCursorScreenPos().X, right - ImGui.CalcTextSize("Remove").X), ImGui.GetCursorScreenPos().Y));
                if (TextButton("Remove"))
                    remove = r;

                SoundChoices(r.MuteVoices, v => { r.MuteVoices = v; plugin.Individual.Refresh(); }, r.MuteFootsteps, v => r.MuteFootsteps = v, r.MuteSkills, v => r.MuteSkills = v, r.MuteCrafting, v => r.MuteCrafting = v);
            }
            if (remove != null)
            {
                Config.RaceRules.Remove(remove);
                plugin.Save();
                plugin.Individual.Refresh();
            }

            ImGuiHelpers.ScaledDummy(2f);
            if (TextButton("+ Add a rule"))
            {
                Config.RaceRules.Add(new RaceRule());
                Config.RaceRulesEnabled = true;
                plugin.Save();
                plugin.Individual.Refresh();
            }

            ImGuiHelpers.ScaledDummy(2f);
            var party = Config.RaceSkipParty;
            if (ImGui.Checkbox("Don't apply to party members", ref party))
            {
                Config.RaceSkipParty = party;
                plugin.Save();
                plugin.Individual.Refresh();
            }
            var friends = Config.RaceSkipFriends;
            if (ImGui.Checkbox("Don't apply to friends", ref friends))
            {
                Config.RaceSkipFriends = friends;
                plugin.Save();
                plugin.Individual.Refresh();
            }
            var fc = Config.RaceSkipFreeCompany;
            if (ImGui.Checkbox("Don't apply to Free Company members", ref fc))
            {
                Config.RaceSkipFreeCompany = fc;
                plugin.Save();
                plugin.Individual.Refresh();
            }
        });
    }

    /// <summary>The three sound checkboxes; footsteps and skills are greyed out until they work.</summary>
    private void SoundChoices(bool voices, Action<bool> setVoices, bool footsteps, Action<bool> setFootsteps, bool skills, Action<bool> setSkills, bool crafting, Action<bool> setCrafting)
    {
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + ImGui.GetFrameHeight() * 1.6f);
        var indentX = ImGui.GetCursorPosX();
        var v = voices;
        if (ImGui.Checkbox("Emotes", ref v))
        {
            setVoices(v);
            plugin.Save();
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Their emotes (the voice and sound effects like clapping),\nplus battle shouts and other voices.");
        NextOnLine("Footsteps", indentX);
        var f = footsteps;
        if (ImGui.Checkbox("Footsteps", ref f))
        {
            setFootsteps(f);
            plugin.Save();
            plugin.Individual.Refresh();
        }
        NextOnLine("Skills and actions", indentX);
        var k = skills;
        if (ImGui.Checkbox("Skills and actions", ref k))
        {
            setSkills(k);
            plugin.Save();
            plugin.Individual.Refresh();
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Sounds of skills, spells and effects, mounting and other animations.");
        NextOnLine("Crafting", indentX);
        var cr = crafting;
        if (ImGui.Checkbox("Crafting", ref cr))
        {
            setCrafting(cr);
            plugin.Save();
            plugin.Individual.Refresh();
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Sounds of their crafting (synthesis actions and their effects),\nonly while they're crafting.");
    }

    /// <summary>Puts the next checkbox on the same line when it fits inside the card, otherwise on a new line.</summary>
    private static void NextOnLine(string nextLabel, float lineStartX)
    {
        var style = ImGui.GetStyle();
        var width = ImGui.GetFrameHeight() + style.ItemInnerSpacing.X + ImGui.CalcTextSize(nextLabel).X;
        if (ImGui.GetItemRectMax().X + style.ItemSpacing.X + width <= Theme.CardInnerRight)
            ImGui.SameLine();
        else
            ImGui.SetCursorPosX(lineStartX);
    }

    private static void Divider()
    {
        ImGuiHelpers.ScaledDummy(1f);
        var y = ImGui.GetCursorScreenPos().Y;
        ImGui.GetWindowDrawList().AddLine(new Vector2(Theme.CardInnerLeft, y), new Vector2(Theme.CardInnerRight, y), ImGui.GetColorU32(Theme.Border with { W = Theme.Border.W * 0.5f }));
        ImGuiHelpers.ScaledDummy(2f);
    }

    /// <summary>Pink text that works like a link.</summary>
    private static bool TextButton(string text)
    {
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(Theme.AccentText, text);
        var hovered = ImGui.IsItemHovered();
        if (hovered)
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
        return hovered && ImGui.IsMouseClicked(ImGuiMouseButton.Left);
    }

    /// <summary>On/off switch next to the status badge: turns crowd muting off or back on.</summary>
    private void DrawPowerSwitch(float rowHeight)
    {
        var enabled = Config.Enabled;
        var pos = ImGui.GetCursorScreenPos();
        ImGui.SetCursorScreenPos(pos + new Vector2(0, (rowHeight - ImGui.GetFrameHeight()) / 2f));
        var clicked = Switch("##power", enabled);
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(enabled ? "On. Click to turn crowd muting off (the ambient sounds stay as they are)." : "Off. Click to turn crowd muting back on.");
        if (clicked)
        {
            Config.Enabled = !enabled;
            plugin.Save();
        }
    }

    private bool IntSlider(string label, string id, ref int value, int min, int max, string format, float width, string tip)
    {
        ImGui.TextColored(Theme.TextSoft, label);
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(tip);
        ImGui.SetNextItemWidth(width);
        var changed = ImGui.SliderInt(id, ref value, min, max, format);
        if (changed)
            value = Math.Clamp(value, min, max); // a typed (Ctrl+click) value can be outside the slider
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(tip + "\nCtrl+click to type a value.");
        if (ImGui.IsItemDeactivatedAfterEdit())
            plugin.Save();
        ImGuiHelpers.ScaledDummy(2f);
        return changed;
    }

    private bool FloatSlider(string label, string id, ref float value, float min, float max, float step, string format, float width, string tip)
    {
        ImGui.TextColored(Theme.TextSoft, label);
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(tip);
        ImGui.SetNextItemWidth(width);
        var changed = ImGui.SliderFloat(id, ref value, min, max, format);
        if (changed)
            value = Math.Clamp(MathF.Round(value / step) * step, min, max);
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(tip + "\nCtrl+click to type a value.");
        if (ImGui.IsItemDeactivatedAfterEdit())
            plugin.Save();
        ImGuiHelpers.ScaledDummy(2f);
        return changed;
    }

    // ---------------------------------------------------------------- server info bar card

    private void DrawServerBarCard()
    {
        Theme.Card("serverbar", () =>
        {
            if (!Theme.CardHeader(plugin.TitleFont, "Server info bar", Config.CollapsedCards, plugin.Save, Config.DtrShown ? "shown" : "hidden"))
                return;
            Theme.BrandText("An entry at the top right of the screen (Umbra can show it too).", Theme.Muted, Theme.CardInnerRight);
            ImGuiHelpers.ScaledDummy(2f);

            var shown = Config.DtrShown;
            if (ImGui.Checkbox("Show Will-o-Muter in the server info bar", ref shown))
            {
                Config.DtrShown = shown;
                plugin.Save();
            }
            if (!Config.DtrShown)
                return;

            var w = Theme.CardInnerWidth;
            Label("Show it");
            ImGui.SetNextItemWidth(Math.Min(w, S(260)));
            using (var combo = ImRaii.Combo("##dtrmode", Config.DtrAlways ? "Always" : "Only while muting a crowd"))
            {
                if (combo.Success)
                {
                    if (ImGui.Selectable("Only while muting a crowd", !Config.DtrAlways)) { Config.DtrAlways = false; plugin.Save(); }
                    if (ImGui.Selectable("Always", Config.DtrAlways)) { Config.DtrAlways = true; plugin.Save(); }
                }
            }

            Label("Text while muting");
            TextRow("muting", Config.DtrMutingTextOn, v => Config.DtrMutingTextOn = v,
                Config.DtrMutingRgb, v => Config.DtrMutingRgb = v,
                Config.DtrMutingText, Configuration.DefaultMutingText, v => Config.DtrMutingText = v, w, "Colour while muting");
            if (Config.DtrAlways)
            {
                Label("Text when not muting");
                TextRow("idle", Config.DtrIdleTextOn, v => Config.DtrIdleTextOn = v,
                    Config.DtrIdleRgb, v => Config.DtrIdleRgb = v,
                    Config.DtrIdleText, Configuration.DefaultIdleText, v => Config.DtrIdleText = v, w, "Colour when not muting");
            }

            // Preview: dark strips like the game's bar, one per state.
            Label("Preview");
            PreviewStrip(true, w);
            if (Config.DtrAlways)
            {
                PreviewStrip(false, w);
                Theme.Wrapped("While muting / when not muting.", Theme.Muted);
            }

            Label("Clicking it");
            ImGui.SetNextItemWidth(Math.Min(w, S(260)));
            using (var combo = ImRaii.Combo("##dtrclick", Config.DtrClickToggles ? "Turns Will-o-Muter on/off" : "Opens the settings"))
            {
                if (combo.Success)
                {
                    if (ImGui.Selectable("Turns Will-o-Muter on/off", Config.DtrClickToggles)) { Config.DtrClickToggles = true; plugin.Save(); }
                    if (ImGui.Selectable("Opens the settings", !Config.DtrClickToggles)) { Config.DtrClickToggles = false; plugin.Save(); }
                }
            }
            Theme.Wrapped("Right-click always opens the settings.", Theme.Muted);
        });
    }

    private void PreviewStrip(bool muted, float w)
    {
        var (text, rgb) = plugin.DtrLook(muted);
        var pos = ImGui.GetCursorScreenPos();
        var h = ImGui.GetTextLineHeight() + S(8);
        var dl = ImGui.GetWindowDrawList();
        dl.AddRectFilled(pos, pos + new Vector2(w, h), ImGui.GetColorU32(new Vector4(0.06f, 0.06f, 0.08f, 1f)), S(6));
        var clock = DateTime.Now.ToString("h:mm tt");
        var cw = ImGui.CalcTextSize(clock).X;
        var ty = pos.Y + S(4);
        dl.AddText(new Vector2(pos.X + w - S(10) - cw, ty), ImGui.GetColorU32(Plugin.GameDefaultColor), clock);
        if (text.Length > 0)
            dl.AddText(new Vector2(pos.X + w - S(10) - cw - S(16) - ImGui.CalcTextSize(text).X, ty), ImGui.GetColorU32(Plugin.ToVector(rgb)), text);
        else
            dl.AddText(new Vector2(pos.X + S(10), ty), ImGui.GetColorU32(Theme.Muted), "(nothing to show: the entry stays hidden)");
        ImGui.Dummy(new Vector2(w, h));
        ImGuiHelpers.ScaledDummy(1f);
    }

    private static void Label(string text)
    {
        ImGuiHelpers.ScaledDummy(2f);
        ImGui.TextColored(Theme.AccentText, text);
    }

    /// <summary>One text setting: [on/off switch] [colour button] [text box] Reset.</summary>
    private void TextRow(string id, bool on, Action<bool> setOn, uint? rgb, Action<uint?> setRgb,
        string value, string fallback, Action<string> set, float width, string colorTitle)
    {
        using var pid = ImRaii.PushId(id);
        ImGui.AlignTextToFramePadding();
        if (Switch("##on", on))
        {
            setOn(!on);
            plugin.Save();
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(on ? "Text on. Turn off to show nothing in this state." : "Text off: nothing is shown in this state. Turn on to show the text.");

        ImGui.SameLine(0, S(6));
        using (ImRaii.Disabled(!on))
        {
            if (ColorButton("##color", rgb))
            {
                pickerColor = Plugin.ToVector(rgb);
                ImGui.OpenPopup("##picker");
            }
            if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                ImGui.SetTooltip(rgb == null ? "Colour: the game's default" : $"Colour: #{rgb:X6}");
            DrawPicker(colorTitle, rgb, setRgb);

            ImGui.SameLine(0, S(6));
            var resetW = ImGui.CalcTextSize("Reset").X;
            ImGui.SetNextItemWidth(Math.Max(S(80), Math.Min(width - (ImGui.GetCursorScreenPos().X - Theme.CardInnerLeft) - resetW - S(12), S(220))));
            var v = value;
            if (ImGui.InputTextWithHint("##text", fallback.Length > 0 ? fallback : "(blank: nothing is shown)", ref v, 40))
            {
                set(v);
                plugin.Save();
            }
            ImGui.SameLine(0, S(10));
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(value == fallback ? Theme.Muted : Theme.AccentText, "Reset");
            if (value != fallback && ImGui.IsItemHovered())
            {
                ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
                if (ImGui.IsMouseClicked(ImGuiMouseButton.Left))
                {
                    set(fallback);
                    plugin.Save();
                }
            }
        }
        if (!on)
            Theme.Wrapped("Off: nothing is shown in this state.", Theme.Muted);
    }

    private Vector4 pickerColor;

    /// <summary>The colour picker popup: any colour, hex/RGB boxes, quick colours, "Game default colour" and Done.</summary>
    private void DrawPicker(string title, uint? rgb, Action<uint?> setRgb)
    {
        using var popup = ImRaii.Popup("##picker");
        if (!popup.Success)
            return;

        ImGui.TextColored(Theme.Muted, title);
        var c = new Vector3(pickerColor.X, pickerColor.Y, pickerColor.Z);
        ImGui.SetNextItemWidth(S(240));
        if (ImGui.ColorPicker3("##pick", ref c, ImGuiColorEditFlags.PickerHueBar | ImGuiColorEditFlags.NoSidePreview | ImGuiColorEditFlags.DisplayHex | ImGuiColorEditFlags.DisplayRgb | ImGuiColorEditFlags.InputRgb))
        {
            pickerColor = new Vector4(c, 1f);
            setRgb(Plugin.FromVector(pickerColor));
            colorDirty = true;
        }
        // Write the settings file once the colour is let go, not on every frame of dragging.
        if (colorDirty && !ImGui.IsAnyItemActive())
        {
            colorDirty = false;
            plugin.Save();
        }

        ImGuiHelpers.ScaledDummy(2f);
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(Theme.Muted, "Quick:");
        var d = ImGui.GetFrameHeight() * 0.8f;
        var dl = ImGui.GetWindowDrawList();
        for (var i = 0; i < Plugin.QuickColors.Length; i++)
        {
            ImGui.SameLine(0, S(6));
            var pos = ImGui.GetCursorScreenPos();
            var q = Plugin.QuickColors[i];
            if (ImGui.InvisibleButton($"##q{i}", new Vector2(d, d)))
            {
                pickerColor = Plugin.ToVector(q);
                setRgb(q);
                plugin.Save();
            }
            var hovered = ImGui.IsItemHovered();
            var center = pos + new Vector2(d / 2f);
            dl.AddCircleFilled(center, d / 2f - S(1), ImGui.GetColorU32(Plugin.ToVector(q)), 24);
            if (rgb == q)
                dl.AddCircle(center, d / 2f + S(2), ImGui.GetColorU32(Theme.Text), 24, S(1.8f));
            else if (hovered)
                dl.AddCircle(center, d / 2f + S(1), ImGui.GetColorU32(Theme.Muted), 24, S(1.2f));
            if (hovered)
                ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
        }

        ImGuiHelpers.ScaledDummy(2f);
        ImGui.TextColored(rgb == null ? Theme.Muted : Theme.AccentText, "Game default colour");
        if (rgb != null && ImGui.IsItemHovered())
        {
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            if (ImGui.IsMouseClicked(ImGuiMouseButton.Left))
            {
                setRgb(null);
                pickerColor = Plugin.GameDefaultColor;
                plugin.Save();
            }
        }
        ImGui.SameLine();
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + Math.Max(0, ImGui.GetContentRegionAvail().X - ImGui.CalcTextSize("Done").X - ImGui.GetStyle().FramePadding.X * 2));
        if (Theme.Button("Done"))
            ImGui.CloseCurrentPopup();
    }

    /// <summary>Small button showing the colour as a dot, with a little arrow.</summary>
    private static bool ColorButton(string id, uint? rgb)
    {
        var h = ImGui.GetFrameHeight();
        var w = h + S(14);
        var pos = ImGui.GetCursorScreenPos();
        var clicked = ImGui.InvisibleButton(id, new Vector2(w, h));
        var hovered = ImGui.IsItemHovered();
        var dl = ImGui.GetWindowDrawList();
        dl.AddRectFilled(pos, pos + new Vector2(w, h), ImGui.GetColorU32(hovered ? Theme.GlassHover : Theme.Field), Theme.R(10));
        dl.AddRect(pos, pos + new Vector2(w, h), ImGui.GetColorU32(hovered ? Theme.Pink : Theme.Border), Theme.R(10));
        var r = h * 0.3f;
        var c = pos + new Vector2(S(6) + r, h / 2f);
        dl.AddCircleFilled(c, r, ImGui.GetColorU32(Plugin.ToVector(rgb)), 24);
        dl.AddCircle(c, r, ImGui.GetColorU32(new Vector4(1, 1, 1, 0.35f)), 24, S(1));
        var ax = c.X + r + S(5);
        var ay = pos.Y + h / 2f;
        dl.AddTriangleFilled(new Vector2(ax, ay - S(2)), new Vector2(ax + S(6), ay - S(2)), new Vector2(ax + S(3), ay + S(2)), ImGui.GetColorU32(Theme.AccentText));
        if (hovered)
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
        return clicked;
    }

    /// <summary>On/off switch (pink when on).</summary>
    private static bool Switch(string id, bool on)
    {
        var h = ImGui.GetFrameHeight() * 0.8f;
        var w = h * 1.9f;
        var pos = ImGui.GetCursorScreenPos() + new Vector2(0, (ImGui.GetFrameHeight() - h) / 2f);
        ImGui.SetCursorScreenPos(new Vector2(pos.X, ImGui.GetCursorScreenPos().Y));
        var clicked = ImGui.InvisibleButton(id, new Vector2(w, ImGui.GetFrameHeight()));
        var hovered = ImGui.IsItemHovered();
        var dl = ImGui.GetWindowDrawList();
        dl.AddRectFilled(pos, pos + new Vector2(w, h), ImGui.GetColorU32(on ? Theme.Pink : hovered ? Theme.GlassHover : Theme.Field), h / 2f);
        dl.AddRect(pos, pos + new Vector2(w, h), ImGui.GetColorU32(on ? Theme.Outline : Theme.Border), h / 2f);
        var r = h / 2f - S(3);
        var cx = on ? pos.X + w - h / 2f : pos.X + h / 2f;
        dl.AddCircleFilled(new Vector2(cx, pos.Y + h / 2f), r, ImGui.GetColorU32(on ? Theme.OnPink : Theme.Text), 20);
        if (hovered)
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
        return clicked;
    }

    // ---------------------------------------------------------------- people tab

    private string addName = string.Empty;
    private int addWorld = -1;
    private string worldFilter = string.Empty;
    private string listSearch = string.Empty;

    private void DrawPeopleCard(bool listOnly = false)
    {
        var ind = plugin.Individual;
        if (!listOnly)
            showWhiteList = false; // the People tab adds to the MuteList by default; the Lists tab shows either list
        Theme.Card("people", () =>
        {
            var right = Theme.CardInnerRight;
            var w = Theme.CardInnerWidth;

            var cardOpen = Theme.CardHeader(plugin.TitleFont, "People", Config.CollapsedCards, plugin.Save,
                $"{Config.MutedPeople.Count} muted · {Config.WhiteList.Count} white-listed");
            if (!showWhiteList)
            {
                var afterTitle = ImGui.GetCursorScreenPos();
                var sw = ImGui.GetFrameHeight() * 0.8f * 1.9f;
                var onText = Config.IndividualEnabled ? "On" : "Off";
                ImGui.SetCursorScreenPos(new Vector2(Theme.CardTitleRight - sw - S(6) - ImGui.CalcTextSize(onText).X,
                    Theme.CardTitleTop + Math.Max(0, (Theme.CardTitleHeight - ImGui.GetFrameHeight()) / 2f)));
                if (Switch("##liston", Config.IndividualEnabled))
                {
                    Config.IndividualEnabled = !Config.IndividualEnabled;
                    plugin.Save();
                    ind.Refresh();
                }
                if (ImGui.IsItemHovered())
                    ImGui.SetTooltip(Config.IndividualEnabled ? "The MuteList is on. Click to stop muting everyone on it." : "The MuteList is off. Click to turn it on.");
                ImGui.SameLine(0, S(6));
                ImGui.AlignTextToFramePadding();
                ImGui.TextColored(Theme.TextSoft, onText);
                ImGui.SetCursorScreenPos(afterTitle);
            }
            if (!cardOpen)
                return;

            Theme.Wrapped(listOnly && showWhiteList
                ? "People who are never muted by the race and gender rules (your MuteList still applies to them)."
                : "People whose sounds you never want to hear.", Theme.Muted);

            if (!listOnly)
            {
                // ---- add someone
                Label("Add someone");
                var target = Plugin.Targets.Target as Dalamud.Game.ClientState.Objects.SubKinds.IPlayerCharacter;
                using (ImRaii.Disabled(target == null))
                {
                    if (Theme.Button("Target to Mutelist"))
                        AddPersonTo(target!, white: false);
                    ImGui.SameLine();
                    if (Theme.Button("Target to Whitelist"))
                        AddPersonTo(target!, white: true);
                }
                if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                    ImGui.SetTooltip(target == null ? "Target a player first." : $"Add {target.Name.TextValue} to the list you pick.");
                ImGui.SameLine();
                ImGui.SetNextItemWidth(Math.Min(S(140), w * 0.32f));
                ImGui.InputTextWithHint("##addname", "First Last", ref addName, 32);
                ImGui.SameLine();
                var list = Individual.Worlds();
                ImGui.SetNextItemWidth(Math.Min(S(110), w * 0.25f));
                using (var combo = ImRaii.Combo("##addworld", addWorld >= 0 && addWorld < list.Count ? list[addWorld].Name : "Server", ImGuiComboFlags.HeightLarge))
                {
                    if (combo.Success)
                    {
                        ImGui.SetNextItemWidth(-1);
                        ImGui.InputTextWithHint("##worldfilter", "Search...", ref worldFilter, 30);
                        for (var i = 0; i < list.Count; i++)
                        {
                            if (worldFilter.Length > 0 && !list[i].Name.Contains(worldFilter, StringComparison.OrdinalIgnoreCase))
                                continue;
                            if (ImGui.Selectable(list[i].Name, i == addWorld))
                                addWorld = i;
                        }
                    }
                }
                ImGui.SameLine();
                using (ImRaii.Disabled(addName.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries).Length != 2 || addWorld < 0))
                {
                    if (Theme.Button("Add"))
                    {
                        AddPerson(addName.Trim(), list[addWorld].Id, list[addWorld].Name, white: false);
                        addName = string.Empty;
                    }
                }
                Theme.Wrapped("Or right-click someone in chat, the party list, the target window, the social windows or the world: \"Add to Mutelist\" or \"Add to Whitelist\" (with the pink O). In Chat 2 it's under \"Integrations\".", Theme.Muted);
            }

            // On the People tab the lists are on the Lists tab; the Lists tab shows the list itself.
            if (!listOnly)
            {
                if (TextButton("Go to Mutelist in Lists"))
                    OpenList("Mutelist");
                ImGui.SameLine(0, S(14));
                if (TextButton("Go to Whitelist in Lists"))
                    OpenList("Whitelist");
                return;
            }

            // ---- the list
            var count = showWhiteList ? Config.WhiteList.Count : Config.MutedPeople.Count;
            Label(showWhiteList ? "On the WhiteList" : "On the MuteList");
            if (count > 6)
            {
                ImGui.SetNextItemWidth(w);
                ImGui.InputTextWithHint("##search", "Search the list...", ref listSearch, 40);
            }
            if (count == 0)
                Theme.Wrapped("Nobody yet.", Theme.Muted);

            bool Matches(string display) => listSearch.Length == 0 || display.Contains(listSearch, StringComparison.OrdinalIgnoreCase);

            if (showWhiteList)
            {
                ListedPerson? removeWhite = null;
                foreach (var p in Config.WhiteList.Where(p => Matches(p.Display)))
                {
                    using var id = ImRaii.PushId($"{p.Name}@{p.WorldId}");
                    Divider();
                    PersonName(p.WorldName, p.Name, true);
                    ImGui.SameLine();
                    ImGui.SetCursorScreenPos(new Vector2(Math.Max(ImGui.GetCursorScreenPos().X, right - ImGui.CalcTextSize("Remove").X), ImGui.GetCursorScreenPos().Y));
                    if (TextButton("Remove"))
                        removeWhite = p;
                }
                if (removeWhite != null)
                    ind.RemoveWhite(removeWhite);
                return;
            }

            MutedPerson? remove = null;
            foreach (var p in Config.MutedPeople.Where(p => Matches(p.Display)))
            {
                using var id = ImRaii.PushId(p.Key);
                Divider();
                var open = openPeople.Contains(p.Key);

                // One line: arrow, on/off, name, and whether they're muted right now.
                ImGui.AlignTextToFramePadding();
                var rowX = ImGui.GetCursorPosX();
                using (Plugin.PluginInterface.UiBuilder.IconFontHandle.Push())
                {
                    if (TextButton((open ? FontAwesomeIcon.CaretDown : FontAwesomeIcon.CaretRight).ToIconString()))
                        ToggleOpen(p.Key);
                }
                if (ImGui.IsItemHovered())
                    ImGui.SetTooltip(open ? "Hide the options." : "Show the options (emotes, footsteps, skills…).");
                ImGui.SameLine(rowX + S(16)); // same spot whichever way the arrow points
                if (Switch("##on", p.Enabled))
                {
                    p.Enabled = !p.Enabled;
                    plugin.Save();
                    ind.Refresh();
                }
                if (ImGui.IsItemHovered())
                    ImGui.SetTooltip(p.Enabled ? "On. Click to pause muting this person." : "Paused. Click to mute this person again.");
                ImGui.SameLine(0, S(8));
                PersonName(p.WorldName, p.Name, p.Enabled);
                if (ImGui.IsItemHovered())
                    ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
                if (ImGui.IsItemClicked())
                    ToggleOpen(p.Key);

                var muted = Config.AllEnabled && Config.IndividualEnabled && p.Enabled
                            && (p.MuteVoices || p.MuteFootsteps || p.MuteSkills || p.MuteCrafting);
                var tag = muted ? "Muted" : "Not muted";
                var tagWidth = ImGui.CalcTextSize(tag).X + S(14);
                ImGui.SameLine();
                ImGui.SetCursorScreenPos(new Vector2(Math.Max(ImGui.GetCursorScreenPos().X, right - tagWidth),
                    ImGui.GetCursorScreenPos().Y + (ImGui.GetFrameHeight() - ImGui.GetTextLineHeight() - S(2)) / 2f));
                Theme.Pill(tag, muted ? Theme.Pink : new Vector4(0.55f, 0.55f, 0.62f, 1f));

                if (!open)
                    continue;

                // The fold-out part with this person's options.
                SoundChoices(p.MuteVoices, v => { p.MuteVoices = v; ind.Refresh(); }, p.MuteFootsteps, v => p.MuteFootsteps = v, p.MuteSkills, v => p.MuteSkills = v, p.MuteCrafting, v => p.MuteCrafting = v);
                ImGui.SetCursorPosX(ImGui.GetCursorPosX() + ImGui.GetFrameHeight() * 1.6f);
                var hide = p.HideEmoteMessages;
                if (ImGui.Checkbox("Hide their emote messages in chat", ref hide))
                {
                    p.HideEmoteMessages = hide;
                    plugin.Save();
                }
                if (ImGui.IsItemHovered())
                    ImGui.SetTooltip("Hides lines like \"Kai waves to you.\" in chat.");
                var removeText = "Remove from MuteList";
                ImGui.SetCursorScreenPos(new Vector2(right - ImGui.CalcTextSize(removeText).X, ImGui.GetCursorScreenPos().Y));
                if (TextButton(removeText))
                    remove = p;
            }
            if (remove != null)
                ind.Remove(remove);

            // A part that couldn't be set up (most likely after a game patch) says so here.
            ImGuiHelpers.ScaledDummy(3f);
            var broken = new List<string>();
            if (!ind.VoiceMutingWorks) broken.Add("emotes");
            if (!ind.FootstepMutingWorks) broken.Add("footsteps");
            if (!ind.SkillMutingWorks) broken.Add("skills, crafting and emote sound effects");
            if (!ind.EmoteEffectMutingWorks) broken.Add("emote sound effects");
            if (broken.Count > 0)
                Theme.Wrapped($"Muting {string.Join(", ", broken)} isn't working right now (most likely a game patch moved things; it comes back with an update).", Theme.Amber);

        });
    }

    private void AddPerson(string name, uint worldId, string worldName, bool white)
    {
        if (white) plugin.Individual.AddWhite(name, worldId, worldName);
        else plugin.Individual.Add(name, worldId, worldName);
    }

    private void AddPersonTo(Dalamud.Game.ClientState.Objects.SubKinds.IPlayerCharacter pc, bool white)
        => AddPerson(pc.Name.TextValue, pc.HomeWorld.RowId, pc.HomeWorld.ValueNullable?.Name.ExtractText() ?? string.Empty, white);

    /// <summary>"[Server] First Last", the server in grey.</summary>
    private static void PersonName(string world, string name, bool active)
    {
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(Theme.Muted, $"[{world}]");
        ImGui.SameLine(0, S(5));
        ImGui.TextColored(active ? Theme.Text : Theme.Muted, name);
    }

    /// <summary>One half of the MuteList / WhiteList switch.</summary>
    private static bool Segment(string label, bool on)
    {
        return Theme.Btn(label, Vector2.Zero, filled: on, on: on);
    }

    // ---------------------------------------------------------------- emotes tab

    private sealed record EmoteInfo(uint Id, string Name, string Command, uint Icon, uint Category);
    private static List<EmoteInfo>? emotes;
    private string emoteSearch = string.Empty;
    private bool emotesOnlyMuted;

    private static List<EmoteInfo> Emotes()
        => emotes ??= Plugin.Data.GetExcelSheet<Lumina.Excel.Sheets.Emote>()
            .Where(e => e.TextCommand.RowId != 0 && !string.IsNullOrWhiteSpace(e.Name.ExtractText()))
            .Select(e => new EmoteInfo(e.RowId, e.Name.ExtractText(), e.TextCommand.ValueNullable?.Command.ExtractText() ?? string.Empty, e.Icon, e.EmoteCategory.RowId))
            .GroupBy(e => e.Name).Select(g => g.First())
            .OrderBy(e => e.Name)
            .ToList();

    private void EmoteSkip(string label, bool value, Action<bool> set)
    {
        if (!ImGui.Checkbox(label, ref value))
            return;
        set(value);
        plugin.Save();
        plugin.Individual.Refresh();
    }

    private void DrawEmotesCard()
    {
        Theme.Card("emotes", () =>
        {
            var right = Theme.CardInnerRight;
            var w = Theme.CardInnerWidth;
            var open = Theme.CardHeader(plugin.TitleFont, "Emotes", Config.CollapsedCards, plugin.Save, $"{Config.MutedEmotes.Count} muted");
            var after = ImGui.GetCursorScreenPos();
            var sw = ImGui.GetFrameHeight() * 0.8f * 1.9f;
            ImGui.SetCursorScreenPos(new Vector2(Theme.CardTitleRight - sw, Theme.CardTitleTop + Math.Max(0, (Theme.CardTitleHeight - ImGui.GetFrameHeight()) / 2f)));
            if (Switch("##emoteson", Config.EmotesEnabled))
            {
                Config.EmotesEnabled = !Config.EmotesEnabled;
                plugin.Save();
            }
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip(Config.EmotesEnabled ? "On. Click to stop muting these emotes." : "Off. Click to mute the emotes you picked.");
            ImGui.SetCursorScreenPos(after);
            if (!open)
                return;
            Theme.BrandText("Pick emotes to mute.", Theme.Muted, right);
            if (TextButton("See the Emotelist"))
                OpenList("Emotelist");

            var self = Config.EmotesMuteSelf;
            if (ImGui.Checkbox("Also when I use them", ref self))
            {
                Config.EmotesMuteSelf = self;
                plugin.Save();
            }
            EmoteSkip("Don't apply to party members", Config.EmotesSkipParty, v => Config.EmotesSkipParty = v);
            EmoteSkip("Don't apply to friends", Config.EmotesSkipFriends, v => Config.EmotesSkipFriends = v);
            EmoteSkip("Don't apply to Free Company members", Config.EmotesSkipFreeCompany, v => Config.EmotesSkipFreeCompany = v);

            ImGuiHelpers.ScaledDummy(2f);
            ImGui.SetNextItemWidth(Math.Max(S(80), w - ImGui.CalcTextSize($"Show muted only ({Config.MutedEmotes.Count})").X - ImGui.GetFrameHeight() - S(20)));
            ImGui.InputTextWithHint("##emotesearch", "Search emotes (name or /command)...", ref emoteSearch, 40);
            ImGui.SameLine();
            ImGui.Checkbox($"Show muted only ({Config.MutedEmotes.Count})", ref emotesOnlyMuted);

            var list = Emotes().Where(e =>
                (!emotesOnlyMuted || Config.MutedEmotes.Contains(e.Id))
                && (emoteSearch.Length == 0 || e.Name.Contains(emoteSearch, StringComparison.OrdinalIgnoreCase)
                    || e.Command.Contains(emoteSearch, StringComparison.OrdinalIgnoreCase))).ToList();

            var h = Math.Min(S(320), list.Count * (ImGui.GetFrameHeight() + ImGui.GetStyle().ItemSpacing.Y) + S(8));
            using (var child = ImRaii.Child("##emotelist", new Vector2(w, Math.Max(h, ImGui.GetFrameHeight() * 2)), false))
            {
                if (child.Success)
                {
                    if (list.Count == 0)
                        Theme.Wrapped(emotesOnlyMuted ? "No emotes muted yet." : "No emote matches your search.", Theme.Muted);
                    var iconSize = ImGui.GetFrameHeight();
                    // Only the rows that can be seen are drawn (and only their icons loaded).
                    var rowH = ImGui.GetFrameHeight() + ImGui.GetStyle().ItemSpacing.Y;
                    var top0 = ImGui.GetCursorPosY();
                    var first = Math.Max(0, (int)((ImGui.GetScrollY() - top0) / rowH));
                    var last = Math.Min(list.Count, first + (int)(ImGui.GetWindowHeight() / rowH) + 2);
                    for (var i = first; i < last; i++)
                    {
                        var e = list[i];
                        ImGui.SetCursorPosY(top0 + i * rowH);
                        using var id = ImRaii.PushId((int)e.Id);
                        var on = Config.MutedEmotes.Contains(e.Id);
                        if (ImGui.Checkbox("##m", ref on))
                        {
                            if (on) Config.MutedEmotes.Add(e.Id);
                            else Config.MutedEmotes.Remove(e.Id);
                            plugin.Save();
                        }
                        ImGui.SameLine();
                        if (e.Icon != 0)
                        {
                            var tex = Plugin.Textures.GetFromGameIcon(new Dalamud.Interface.Textures.GameIconLookup(e.Icon)).GetWrapOrEmpty();
                            ImGui.Image(tex.Handle, new Vector2(iconSize));
                            ImGui.SameLine();
                        }
                        ImGui.AlignTextToFramePadding();
                        ImGui.TextColored(on ? Theme.Text : Theme.TextSoft, e.Name);
                        if (e.Command.Length > 0)
                        {
                            ImGui.SameLine();
                            ImGui.TextColored(Theme.Muted, e.Command);
                        }
                    }
                    if (list.Count > 0)
                    {
                        ImGui.SetCursorPosY(top0 + list.Count * rowH - ImGui.GetStyle().ItemSpacing.Y);
                        ImGui.Dummy(new Vector2(1, 0));
                    }
                }
            }

            if (Config.MutedEmotes.Count > 0)
            {
                ImGuiHelpers.ScaledDummy(2f);
                if (TextButton("Unmute all"))
                    ImGui.OpenPopup("##unmuteall");
                using var popup = ImRaii.Popup("##unmuteall");
                if (popup.Success)
                {
                    ImGui.TextColored(Theme.Text, $"Unmute all {Config.MutedEmotes.Count} emotes?");
                    if (Theme.Button("Unmute all"))
                    {
                        Config.MutedEmotes.Clear();
                        plugin.Save();
                        ImGui.CloseCurrentPopup();
                    }
                    ImGui.SameLine();
                    if (ImGui.Button("Cancel"))
                        ImGui.CloseCurrentPopup();
                }
            }
            Theme.Wrapped("Mutes the emote's voice and its sound effects (like clapping).", Theme.Muted);
        });
    }

    // ---------------------------------------------------------------- minions tab

    /// <summary>One checkbox line on a card; a change is saved and applied straight away.</summary>
    private void CheckRow(string label, bool value, Action<bool> set)
    {
        if (!ImGui.Checkbox(label, ref value))
            return;
        set(value);
        plugin.Save();
        plugin.Individual.Refresh();
    }

    private static List<(uint Id, string Name)>? minionList;
    private static Dictionary<string, uint[]> minionRows = new();
    private string minionSearch = string.Empty;

    /// <summary>The minion picker shows only the minions that are being blocked.</summary>
    private bool minionsBlockingOnly;

    /// <summary>
    /// Every minion from the game's Companion sheet, one entry per name. A name can have several sheet rows,
    /// so every row for it is kept in <see cref="minionRows"/> and all of them are muted together.
    /// </summary>
    private static List<(uint Id, string Name)> Minions()
    {
        if (minionList != null)
            return minionList;
        var rows = Plugin.Data.GetExcelSheet<Lumina.Excel.Sheets.Companion>()
            .Select(m => (Id: m.RowId, Name: m.Singular.ExtractText()))
            .Where(m => !string.IsNullOrWhiteSpace(m.Name))
            .Select(m => (m.Id, Name: char.ToUpperInvariant(m.Name[0]) + m.Name[1..]))
            .ToList();
        minionRows = rows.GroupBy(m => m.Name).ToDictionary(g => g.Key, g => g.Select(m => m.Id).Distinct().ToArray());
        minionList = rows.GroupBy(m => m.Name).Select(g => g.First()).OrderBy(m => m.Name).ToList();
        return minionList;
    }

    /// <summary>The minions to pick from: a search box, select all / clear, and a scrolling list of checkboxes.</summary>
    private void DrawMinionPicker()
    {
        var shown = Minions()
            .Where(m => minionSearch.Length == 0 || m.Name.Contains(minionSearch, StringComparison.OrdinalIgnoreCase))
            .Where(m => !minionsBlockingOnly || minionRows[m.Name].Any(Config.MutedMinions.Contains))
            .ToList();

        ImGui.SetNextItemWidth(Theme.CardInnerWidth);
        ImGui.InputTextWithHint("##minionsearch", "Search minions", ref minionSearch, 64);
        if (Theme.SmallButton("Select shown"))
        {
            foreach (var m in shown)
                Config.MutedMinions.UnionWith(minionRows[m.Name]);
            plugin.Save();
            plugin.Individual.Refresh();
        }
        ImGui.SameLine();
        if (Theme.SmallButton("Clear"))
        {
            Config.MutedMinions.Clear();
            plugin.Save();
            plugin.Individual.Refresh();
        }
        ImGui.SameLine();
        ImGui.TextColored(Theme.Muted, $"{Config.MutedMinions.Count} picked");

        using var list = ImRaii.Child("##minionlist", new Vector2(0, S(180)), true);
        if (!list.Success)
            return;
        if (shown.Count == 0)
            Theme.Wrapped("No minion matches your search.", Theme.Muted);
        foreach (var m in shown)
        {
            var ids = minionRows[m.Name];
            var on = ids.Any(Config.MutedMinions.Contains);
            if (!ImGui.Checkbox(m.Name, ref on))
                continue;
            foreach (var id in ids)
            {
                if (on) Config.MutedMinions.Add(id);
                else Config.MutedMinions.Remove(id);
            }
            plugin.Save();
            plugin.Individual.Refresh();
        }
    }

    /// <summary>A labelled part of a card that folds away: a chevron and the label; clicking either one folds it.</summary>
    private void SubSection(string id, string title, Action body)
    {
        var closed = Config.CollapsedCards.Contains(id);
        ImGuiHelpers.ScaledDummy(2f);
        var start = ImGui.GetCursorScreenPos();
        ImGui.AlignTextToFramePadding();
        using (ImRaii.PushFont(UiBuilder.IconFont))
            ImGui.TextColored(Theme.Muted, (closed ? FontAwesomeIcon.ChevronRight : FontAwesomeIcon.ChevronDown).ToIconString());
        ImGui.SameLine(0, S(6));
        ImGui.AlignTextToFramePadding();
        // Sub-headings use the pink heading font, like the card titles.
        using (plugin.TitleFont.Available ? plugin.TitleFont.Push() : null)
        {
            ImGui.SetWindowFontScale(0.55f);
            ImGui.TextColored(Theme.Pink, title);
            ImGui.SetWindowFontScale(1f);
        }
        var end = ImGui.GetItemRectMax();
        var after = ImGui.GetCursorScreenPos();

        ImGui.SetCursorScreenPos(start);
        if (ImGui.InvisibleButton("##sub" + id, new Vector2(Math.Max(end.X - start.X, 1), Math.Max(end.Y - start.Y, ImGui.GetFrameHeight()))))
        {
            if (!Config.CollapsedCards.Remove(id))
                Config.CollapsedCards.Add(id);
            plugin.Save();
            Theme.CardToggled = true;
        }
        if (ImGui.IsItemHovered())
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
        ImGui.SetCursorScreenPos(after);

        if (!closed)
            body();
    }

    private void DrawMinionsCard()
    {
        Theme.Card("minions", () =>
        {
            var right = Theme.CardInnerRight;
            var open = Theme.CardHeader(plugin.TitleFont, "Minions", Config.CollapsedCards, plugin.Save);
            var after = ImGui.GetCursorScreenPos();
            var sw = ImGui.GetFrameHeight() * 0.8f * 1.9f;
            ImGui.SetCursorScreenPos(new Vector2(Theme.CardTitleRight - sw, Theme.CardTitleTop + Math.Max(0, (Theme.CardTitleHeight - ImGui.GetFrameHeight()) / 2f)));
            if (Switch("##minionson", Config.MinionsEnabled))
            {
                Config.MinionsEnabled = !Config.MinionsEnabled;
                plugin.Save();
                plugin.Individual.Refresh();
            }
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip(Config.MinionsEnabled ? "On. Click to let minions play their sounds again." : "Off. Click to mute the minions you picked.");
            ImGui.SetCursorScreenPos(after);
            if (!open)
                return;

            Theme.BrandText("Mute the footsteps and action sounds of minions, the little companions that follow players around.", Theme.Muted, right);
            if (TextButton("See the Minionlist"))
                OpenList("Minionlist");
            Divider();

            SubSection("minions.which", "Which minions", () =>
            {
                if (ImGui.RadioButton("All minions", Config.MinionsAll) && !Config.MinionsAll)
                {
                    Config.MinionsAll = true;
                    plugin.Save();
                    plugin.Individual.Refresh();
                }
                ImGui.SameLine();
                if (ImGui.RadioButton("Only the ones I pick", !Config.MinionsAll) && Config.MinionsAll)
                {
                    Config.MinionsAll = false;
                    plugin.Save();
                    plugin.Individual.Refresh();
                }
                ImGui.SameLine(0, S(6));
                ImGui.Checkbox("Currently blocking", ref minionsBlockingOnly);
                if (!Config.MinionsAll)
                    DrawMinionPicker();
                var own = plugin.Individual.OwnMinionId;
                ImGui.TextColored(Theme.Muted, own == 0
                    ? "You have no minion out."
                    : "Your minion out now" + (Config.MutedMinions.Contains(own) ? " is picked." : " is not picked."));
            });
            Divider();

            SubSection("minions.whose", "Whose minions", () =>
            {
                CheckRow("My own minion too", Config.MinionMuteOwn, v => Config.MinionMuteOwn = v);
                CheckRow("Keep party and alliance minions", Config.MinionSkipParty, v => Config.MinionSkipParty = v);
                CheckRow("Keep friends' minions", Config.MinionSkipFriends, v => Config.MinionSkipFriends = v);
                CheckRow("Keep Free Company minions", Config.MinionSkipFreeCompany, v => Config.MinionSkipFreeCompany = v);
            });
        });
    }

    // ---------------------------------------------------------------- list tab

    /// <summary>The List tab's open list: Whitelist, Mutelist, Minionlist or Emotelist.</summary>
    private string listTab = "Mutelist";

    /// <summary>Opens the List tab on one of its lists (used by the links on the other tabs).</summary>
    private void OpenList(string tab)
    {
        listTab = tab;
        mainTab = "List";
    }

    private void DrawListTab()
    {
        foreach (var tab in new[] { "Whitelist", "Mutelist", "Minionlist", "Emotelist" })
        {
            if (Segment(tab, listTab == tab))
                listTab = tab;
            ImGui.SameLine(0, S(8));
        }
        ImGui.NewLine();
        ImGuiHelpers.ScaledDummy(2f);

        switch (listTab)
        {
            case "Whitelist":
                showWhiteList = true;
                DrawPeopleCard(listOnly: true);
                break;
            case "Minionlist":
                DrawMinionListCard();
                break;
            case "Emotelist":
                DrawEmoteListCard();
                break;
            default:
                showWhiteList = false;
                DrawPeopleCard(listOnly: true);
                break;
        }
    }

    /// <summary>The minions being blocked, with a Remove button for each name.</summary>
    private void DrawMinionListCard()
    {
        var names = Minions();
        var nameOf = new Dictionary<uint, string>();
        foreach (var (name, ids) in minionRows)
            foreach (var id in ids)
                nameOf[id] = name;

        Theme.Card("minionlist", () =>
        {
            var open = Theme.CardHeader(plugin.TitleFont, "Minionlist", Config.CollapsedCards, plugin.Save,
                $"{Config.MutedMinions.Count} blocked");
            if (!open)
                return;

            Theme.Wrapped(Config.MinionsAll
                ? "Every minion is blocked right now (All minions on the Minions tab). Choose Only the ones I pick there to block just these."
                : "The minions being blocked. Remove one to let its sounds play again.", Theme.Muted);
            if (Config.MutedMinions.Count == 0)
            {
                Theme.Wrapped("No minions blocked yet. Pick some on the Minions tab, or right-click a minion.", Theme.Muted);
                return;
            }

            var rows = Config.MutedMinions
                .Select(id => (Id: id, Name: nameOf.TryGetValue(id, out var n) ? n : $"Minion {id}"))
                .OrderBy(r => r.Name)
                .GroupBy(r => r.Name)
                .ToList();
            foreach (var group in rows)
            {
                Divider();
                ImGui.AlignTextToFramePadding();
                ImGui.TextColored(Theme.Text, group.Key);
                ImGui.SameLine();
                if (TextButton("Remove"))
                {
                    foreach (var r in group)
                        Config.MutedMinions.Remove(r.Id);
                    if (minionRows.TryGetValue(group.Key, out var ids))
                        foreach (var id in ids)
                            Config.MutedMinions.Remove(id);
                    plugin.Save();
                    plugin.Individual.Refresh();
                }
            }
            if (names.Count == 0)
                return;
            Divider();
            if (Theme.SmallButton("Clear all"))
            {
                Config.MutedMinions.Clear();
                plugin.Save();
                plugin.Individual.Refresh();
            }
        });
    }

    /// <summary>The emotes muted for everyone, with a Remove button for each.</summary>
    private void DrawEmoteListCard()
    {
        var nameOf = Emotes().GroupBy(e => e.Id).ToDictionary(g => g.Key, g => g.First().Name);
        Theme.Card("emotelist", () =>
        {
            var open = Theme.CardHeader(plugin.TitleFont, "Emotelist", Config.CollapsedCards, plugin.Save,
                $"{Config.MutedEmotes.Count} muted");
            if (!open)
                return;

            Theme.Wrapped("Emotes muted for everyone. Remove one to let it play again.", Theme.Muted);
            if (Config.MutedEmotes.Count == 0)
            {
                Theme.Wrapped("No emotes muted yet. Pick some on the Emotes tab.", Theme.Muted);
                return;
            }

            foreach (var id in Config.MutedEmotes.OrderBy(id => nameOf.TryGetValue(id, out var n) ? n : string.Empty))
            {
                Divider();
                ImGui.AlignTextToFramePadding();
                ImGui.TextColored(Theme.Text, nameOf.TryGetValue(id, out var name) ? name : $"Emote {id}");
                ImGui.SameLine();
                if (TextButton("Remove"))
                {
                    Config.MutedEmotes.Remove(id);
                    plugin.Save();
                    plugin.Individual.Refresh();
                }
            }
            Divider();
            if (Theme.SmallButton("Clear all"))
            {
                Config.MutedEmotes.Clear();
                plugin.Save();
                plugin.Individual.Refresh();
            }
        });
    }

    // ---------------------------------------------------------------- settings tab: import / export

    private readonly Dalamud.Interface.ImGuiFileDialog.FileDialogManager fileDialog = new();
    private bool transferWhite;
    private string importText = string.Empty;
    private string? transferMessage;
    private bool transferError;

    private void DrawImportExportCard()
    {
        var ind = plugin.Individual;
        Theme.Card("transfer", () =>
        {
            var w = Theme.CardInnerWidth;
            if (!Theme.CardHeader(plugin.TitleFont, "Import / Export", Config.CollapsedCards, plugin.Save))
                return;
            Theme.Wrapped("Share your lists or keep a copy. One person per line: [Server] First Last", Theme.Muted);
            ImGuiHelpers.ScaledDummy(2f);
            if (ImGui.RadioButton($"MuteList ({Config.MutedPeople.Count})", !transferWhite)) transferWhite = false;
            ImGui.SameLine();
            if (ImGui.RadioButton($"WhiteList ({Config.WhiteList.Count})", transferWhite)) transferWhite = true;
            var listName = transferWhite ? "WhiteList" : "MuteList";

            // ---- export
            Label("Export");
            var export = transferWhite
                ? Individual.Export(Config.WhiteList.Select(p => (p.Name, p.WorldName)))
                : Individual.Export(Config.MutedPeople.Select(p => (p.Name, p.WorldName)));
            var lines = Math.Clamp(export.Split('\n').Length, 2, 8);
            var ro = export;
            ImGui.InputTextMultiline("##export", ref ro, 100000, new Vector2(w, ImGui.GetTextLineHeightWithSpacing() * lines + S(8)), ImGuiInputTextFlags.ReadOnly);
            using (ImRaii.Disabled(export.Length == 0))
            {
                if (Theme.Button("Copy"))
                {
                    ImGui.SetClipboardText(export);
                    SetTransfer($"Copied your {listName}.", false);
                }
                ImGui.SameLine();
                if (Theme.Button("Save as file..."))
                {
                    var text = export;
                    fileDialog.SaveFileDialog("Save your " + listName, ".txt", $"Will-o-Muter {listName}.txt", ".txt", (ok, path) =>
                    {
                        if (!ok) return;
                        try
                        {
                            System.IO.File.WriteAllText(path, text);
                            SetTransfer($"Saved as {System.IO.Path.GetFileName(path)}.", false);
                        }
                        catch (Exception e)
                        {
                            SetTransfer($"Couldn't save the file: {e.Message}", true);
                        }
                    });
                }
            }

            // ---- import
            Label("Import");
            ImGui.InputTextMultiline("##import", ref importText, 100000, new Vector2(w, ImGui.GetTextLineHeightWithSpacing() * 5 + S(8)));
            var (people, skipped) = Individual.Parse(importText);
            var already = people.Count(p => transferWhite ? ind.FindWhite(p.Name, p.WorldId) != null : ind.Find(p.Name, p.WorldId) != null);
            var fresh = people.Count - already;
            if (importText.Trim().Length > 0)
            {
                ImGui.TextColored(Theme.Green, $"{fresh} new");
                if (already > 0) { ImGui.SameLine(); ImGui.TextColored(Theme.Muted, $"· {already} already on the list"); }
                if (skipped.Count > 0)
                {
                    ImGui.SameLine();
                    ImGui.TextColored(Theme.Amber, $"· {skipped.Count} skipped");
                    if (ImGui.IsItemHovered())
                        ImGui.SetTooltip(string.Join("\n", skipped.Take(15)) + (skipped.Count > 15 ? $"\n… and {skipped.Count - 15} more" : string.Empty));
                }
            }
            using (ImRaii.Disabled(fresh == 0))
            {
                if (Theme.Button($"Add to {listName}"))
                {
                    var added = people.Count(p => transferWhite ? ind.AddWhite(p.Name, p.WorldId, p.WorldName) : ind.Add(p.Name, p.WorldId, p.WorldName));
                    SetTransfer($"Added {added} to your {listName}.", false);
                    importText = string.Empty;
                }
            }
            ImGui.SameLine();
            using (ImRaii.Disabled(people.Count == 0))
            {
                if (Theme.Button($"Replace {listName}"))
                    ImGui.OpenPopup("##confirmreplace");
            }
            ImGui.SameLine();
            if (Theme.Button("Open file..."))
            {
                fileDialog.OpenFileDialog("Open a list", ".txt", (ok, paths) =>
                {
                    if (!ok || paths.Count == 0) return;
                    try
                    {
                        importText = System.IO.File.ReadAllText(paths[0]);
                    }
                    catch (Exception e)
                    {
                        SetTransfer($"Couldn't read the file: {e.Message}", true);
                    }
                }, 1);
            }

            using (var popup = ImRaii.Popup("##confirmreplace"))
            {
                if (popup.Success)
                {
                    ImGui.TextColored(Theme.Text, $"Replace your whole {listName} with these {people.Count} people?");
                    if (Theme.Button("Replace"))
                    {
                        if (transferWhite)
                        {
                            Config.WhiteList.Clear();
                            foreach (var p in people) ind.AddWhite(p.Name, p.WorldId, p.WorldName);
                        }
                        else
                        {
                            Config.MutedPeople.Clear();
                            foreach (var p in people) ind.Add(p.Name, p.WorldId, p.WorldName);
                        }
                        plugin.Save();
                        ind.Refresh();
                        SetTransfer($"Your {listName} now has {people.Count} people.", false);
                        importText = string.Empty;
                        ImGui.CloseCurrentPopup();
                    }
                    ImGui.SameLine();
                    if (ImGui.Button("Cancel"))
                        ImGui.CloseCurrentPopup();
                }
            }

            if (transferMessage != null)
                Theme.Wrapped(transferMessage, transferError ? Theme.Amber : Theme.AccentText);
        });
    }

    private void SetTransfer(string message, bool error)
    {
        transferMessage = message;
        transferError = error;
    }

    // ---------------------------------------------------------------- footer

    private void DrawFooter()
    {
        ImGuiHelpers.ScaledDummy(2f);
        var spacing = ImGui.GetStyle().ItemSpacing.X;
        var linkW = Math.Max(S(80), (ImGui.GetContentRegionAvail().X - spacing * 2) / 3f);

        if (Theme.LinkButton("##kofi", FontAwesomeIcon.Coffee, "Ko-fi", rainbow: true, width: linkW))
            Util.OpenLink(Theme.KofiUrl);
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Support me on Ko-fi");
        ImGui.SameLine();
        if (Theme.LinkButton("##github", FontAwesomeIcon.CodeBranch, "GitHub", width: linkW))
            Util.OpenLink(GitHubUrl);
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(GitHubUrl);
        ImGui.SameLine();
        if (Theme.DiscordButton("##discord", plugin.DiscordLogo, linkW))
            Util.OpenLink(Theme.DiscordUrl);
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Join the Will-o Discord");
    }
}
