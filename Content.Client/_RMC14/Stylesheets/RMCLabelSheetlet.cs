using Content.Client.Stylesheets;
using Content.Client.Stylesheets.Fonts;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using static Content.Client.Stylesheets.StylesheetHelpers;

namespace Content.Client._RMC14.Stylesheets;

[CommonSheetlet]
public sealed class RMCLabelSheetlet : Sheetlet<PalettedStylesheet>
{
    public override StyleRule[] GetRules(PalettedStylesheet sheet, object config)
    {
        return
        [
            E<Label>()
                .Class(CMStyleClasses.CMLabelAlignLeft)
                .AlignMode(Label.AlignMode.Left),
            E<Label>()
                .Class("LabelBig")
                .Font(sheet.BaseFont.GetFont(16)),
            E<Label>()
                .Class("LabelSmall")
                .Font(sheet.BaseFont.GetFont(10)),
            E<RichTextLabel>()
                .Class(StyleClass.LabelSubText)
                .Font(sheet.BaseFont.GetFont(10))
                .FontColor(Color.DarkGray),
            E<RichTextLabel>()
                .Class(StyleClass.LabelKeyText)
                .Font(sheet.BaseFont.GetFont(12, FontKind.Bold))
                .Modulate(sheet.HighlightPalette.Text),
        ];
    }
}
