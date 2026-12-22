cmd-fixpower-desc = Force the RMCPowerSystem to recalculate all power related entities.
cmd-fixpower-help = Usage: fixpower

cmd-nukemap-desc = Kills and destroys everything on a map!
cmd-nukemap-help = nukemap <mapID> [spareShelters=true]

cmd-shakemap-desc = Shakes the camera of all players on a provided map.
cmd-shakemap-help = shakemap [mapID] [number of shakes] [shake strength]

cmd-unlockvehicle-desc = Adds the vehicle to the vehicle lift.
cmd-unlockvehicle-help = unlockvehicle <entity>
cmd-unlockvehicle-hint = Entities that are valid vehicles.

cmd-rmcorgandamage-desc = Hurts an organ, or heals it with a negative amount.
cmd-rmcorgandamage-help = Usage: {$command} <organ> <amount> [entity]
cmd-rmcorgandamage-arg-organ = <organ>
cmd-rmcorgandamage-arg-amount = <amount, negative heals>
cmd-rmcorgandamage-arg-target = [entity, yourself if left out]
cmd-rmcorgandamage-error-organ = {CAPITALIZE(THE($target))} has no organ that can be hurt in slot {$organ}.
cmd-rmcorgandamage-done = {CAPITALIZE(THE($organ))} of {THE($target)} is now at {$damage} damage and {$status ->
    [Healthy] healthy
    [LittleBruised] a little bruised
    [Bruised] bruised
   *[Broken] broken
}.
