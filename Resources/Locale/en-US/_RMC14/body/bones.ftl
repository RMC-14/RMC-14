rmc-bones-break-self = Something feels like it shattered in your {$limb}!
rmc-bones-break-others = You hear a loud cracking sound coming from {THE($target)}!

rmc-bones-withstand-self = Your {$limb} manages to withstand the blow!
rmc-bones-withstand-others = {CAPITALIZE(THE($target))} seems to withstand the blow!

rmc-bones-examine-broken = [color=#d10a0a]Your {$limb} is [bold]broken[/bold].[/color]

rmc-bones-drop-self = You {$cry ->
    [0] scream in pain and
    [1] let out a sharp cry and
   *[other] cry out and
} drop what was in your {$hand}!
rmc-bones-drop-others = {CAPITALIZE(THE($target))} {$cry ->
    [0] screams in pain and
    [1] lets out a sharp cry and
   *[other] cries out and
} drops what was in {POSS-ADJ($target)} {$hand}!

rmc-bones-fall = You can't stand on broken legs!
