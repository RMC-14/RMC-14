rmc-bones-break-self = Something feels like it shattered in your {$limb}!
rmc-bones-break-others = You hear a loud cracking sound coming from {THE($target)}!

rmc-bones-withstand-self = Your {$limb} manages to withstand the blow!
rmc-bones-withstand-others = {CAPITALIZE(THE($target))} seems to withstand the blow!

rmc-bones-examine-broken = [color=#d10a0a]Your {$limb} is [bold]broken[/bold].[/color]
rmc-bones-examine-broken-splinted = [color=#d10a0a]Your {$limb} is [bold]broken[/bold], but is [color=yellow]{$nano ->
    [true] nanosplinted
   *[false] splinted
}[/color].[/color]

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

rmc-bones-walking-organ = You feel broken bones moving in your {$limb}!

rmc-splint-examine = [color=#d10a0a]{CAPITALIZE(SUBJECT($target))} {CONJUGATE-HAVE($target)} a {$nano ->
    [true] nanosplint
   *[false] splint
} on {POSS-ADJ($target)} {$limb}![/color]
rmc-splint-examine-self = [color=green]You have a {$nano ->
    [true] nanosplint
   *[false] splint
} on your {$limb}![/color]

rmc-splint-robotic = This isn't useful at all on a robotic limb.
rmc-splint-missing = {$self ->
    [true] You don't
   *[false] {CAPITALIZE(THE($target))} doesn't
} have a {$limb}!
rmc-splint-already = {$self ->
    [true] Your
   *[false] {CAPITALIZE(THE($target))}'s
} {$limb} is already splinted!
rmc-splint-using-hand = You can't apply a splint to the {$limb} you're using!

rmc-splint-start-self = You fumble with the splint as you start splinting your {$limb}.
rmc-splint-start-user = You start splinting {THE($target)}'s {$limb}.
rmc-splint-start-target = {CAPITALIZE(THE($user))} starts splinting your {$limb}.

rmc-splint-finish-self = You finish splinting your {$limb}.
rmc-splint-finish-user = You finish splinting {THE($target)}'s {$limb}.
rmc-splint-finish-target = {CAPITALIZE(THE($user))} finishes splinting your {$limb}.
rmc-splint-finish-others = {CAPITALIZE(THE($user))} finishes splinting {$self ->
    [true] {POSS-ADJ($user)}
   *[false] {THE($target)}'s
} {$limb}.

rmc-splint-break = The splint on your {$limb} comes apart!

rmc-splint-remove-verb = Remove splint
rmc-splint-remove-verb-limb = {CAPITALIZE($limb)}{$nano ->
    [true] {" "}(nanosplint)
   *[false] {""}
}
rmc-splint-remove-verb-all = All splints

rmc-splint-remove-no-hand = You can't take splints off without a hand.
rmc-splint-remove-other-hand = You need to use your other hand to take the splint off your {$limb}!
rmc-splint-remove-none = There are no splints to take off.
rmc-splint-remove-gone = The splints were taken off before you could finish.

rmc-splint-remove-start-self = You start taking the splint off your {$limb}.
rmc-splint-remove-start-user = You start taking the splint off {THE($target)}'s {$limb}.
rmc-splint-remove-start-target = {CAPITALIZE(THE($user))} starts taking the splint off your {$limb}.

rmc-splint-remove-finish-self = You take the splint off your {$limb}.
rmc-splint-remove-finish-user = You take the splint off {THE($target)}'s {$limb}.
rmc-splint-remove-finish-target = {CAPITALIZE(THE($user))} takes the splint off your {$limb}.
rmc-splint-remove-finish-others = {CAPITALIZE(THE($user))} takes the splint off {$self ->
    [true] {POSS-ADJ($user)}
   *[false] {THE($target)}'s
} {$limb}.

rmc-splint-remove-all-start-self = You start taking your splints off.
rmc-splint-remove-all-start-user = You start taking {THE($target)}'s splints off.
rmc-splint-remove-all-start-target = {CAPITALIZE(THE($user))} starts taking your splints off.

rmc-splint-remove-all-finish-self = You take your splints off.
rmc-splint-remove-all-finish-user = You take {THE($target)}'s splints off.
rmc-splint-remove-all-finish-target = {CAPITALIZE(THE($user))} takes your splints off.
rmc-splint-remove-all-finish-others = {CAPITALIZE(THE($user))} takes {$self ->
    [true] {POSS-ADJ($user)}
   *[false] {THE($target)}'s
} splints off.
