using Content.Client.Stylesheets;
using Content.Client.Stylesheets.Fonts;
using Content.Client.Stylesheets.SheetletConfigs;
using Content.Client.Stylesheets.Stylesheets;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using static Content.Client.Stylesheets.StylesheetHelpers;

namespace Content.Client._RMC14.Stylesheets;

[CommonSheetlet]
public sealed class RMCSpeechBubbleSheetlet<T> : Sheetlet<T> where T : PalettedStylesheet, ITooltipConfig
{
    public override StyleRule[] GetRules(T sheet, object config)
    {
        ITooltipConfig tooltipCfg = sheet;

        var tooltipBox = sheet.GetTextureOr(tooltipCfg.TooltipBoxPath, NanotrasenStylesheet.TextureRoot)
            .IntoPatch(StyleBox.Margin.All, 2);
        tooltipBox.SetContentMarginOverride(StyleBox.Margin.Horizontal, 7);

        return
        [
            E<PanelContainer>()
                .Class("speechBox", "commanderSpeech")
                .Panel(tooltipBox),
            E<PanelContainer>()
                .Class("speechBox", "commanderSpeech")
                .ParentOf(E<RichTextLabel>().Class("bubbleContent"))
                .Prop(Label.StylePropertyFont, sheet.BaseFont.GetFont(16, FontKind.Bold)),
            E<PanelContainer>()
                .Class("speechBox", "megaphoneSpeech")
                .Panel(tooltipBox),
            E<PanelContainer>()
                .Class("speechBox", "megaphoneSpeech")
                .ParentOf(E<RichTextLabel>().Class("bubbleContent"))
                .Prop(Label.StylePropertyFont, sheet.BaseFont.GetFont(20, FontKind.Bold)),
        ];
    }
}
