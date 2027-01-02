using Content.Client.Stylesheets;
using Content.Client.Stylesheets.SheetletConfigs;
using Content.Client.Stylesheets.Stylesheets;
using Content.Client.UserInterface.Systems.Chat.Controls;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using static Content.Client.Stylesheets.StylesheetHelpers;

namespace Content.Client._RMC14.Stylesheets;

[CommonSheetlet]
public sealed class RMCButtonSheetlet<T> : Sheetlet<T> where T : PalettedStylesheet, IButtonConfig
{
    public override StyleRule[] GetRules(T sheet, object config)
    {
        IButtonConfig btnCfg = sheet;

        var selectorButton = new StyleBoxTexture
        {
            Texture = sheet.GetTextureOr(btnCfg.RoundedButtonBorderedPath, NanotrasenStylesheet.TextureRoot),
        };
        selectorButton.SetPatchMargin(StyleBox.Margin.All, 5);
        selectorButton.SetPadding(StyleBox.Margin.All, 2);

        return
        [
            E<Button>()
                .Class("chatSelectorOptionButton")
                .Box(selectorButton),

            E<Button>()
                .Class(ContainerButton.StyleClassButton)
                .Class(ChannelSelectorItemButton.StyleClassChatSelectorOptionButton)
                .Box(selectorButton),

            E<Button>()
                .Class(ContainerButton.StyleClassButton)
                .Class(ChatInputBox.StyleClassChatFilterOptionButton)
                .Box(selectorButton),

            E<TextEdit>()
                .Class("BusinessCardEdit")
                .Prop("font-color", new Color(25, 25, 25)),
        ];
    }
}
