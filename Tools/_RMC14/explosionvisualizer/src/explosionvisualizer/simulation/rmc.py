from collections import defaultdict


CARDINALS = [
    (1, 0),
    (-1, 0),
    (0, 1),
    (0, -1),
]

DIAGONALS = [
    (1, 1),
    (-1, 1),
    (1, -1),
    (-1, -1),
]


def explosion_flood(
    total_intensity: float,
    slope: float,
    max_intensity: float,
) -> dict[tuple[int, int], float]:
    """
    Simulates RMC's flood-fill explosion algorithm.

    Returns a dictionary which maps cartesian coordinates (relative to the explosion's epicenter) to the explosion power at those coordinates.
    """

    step = slope / 2

    intensity_map = defaultdict(float)

    # tiles discovered by the alogirmth
    discovered = set()

    # tiles discovered per iteration
    iteration_tiles = defaultdict(list)

    # tiles which can still accumulate intensity
    active = set()

    # initial tile
    iteration_tiles[0].append((0, 0))
    active.add((0, 0))
    discovered.add((0, 0))

    intensity_map[(0, 0)] = step

    remaining = total_intensity
    intensity_this_tick = step
    iteration = 0

    while remaining > 0:

        # active tiles that have reached max intensity become inactive
        for tile in discovered:
            if intensity_map[tile] == max_intensity and tile in active:
                active.remove(tile)

        # if we don't have enough energy left, use a smaller step size
        if step * len(active) > remaining:
            intensity_this_tick = remaining / len(active)

        # add our step size to each active tile
        for tile in active:
            intensity_map[tile] = min(
                max_intensity,
                intensity_this_tick + intensity_map[tile],
            )

        # maintain budget
        remaining -= len(active) * intensity_this_tick

        if remaining <= 0:
            break

        additions = set()

        # expand cardinally from discovered tiles one iteration ago
        for x, y in iteration_tiles.get(iteration - 1, []):
            for dx, dy in CARDINALS:
                tile = (x + dx, y + dy)

                if tile not in discovered:
                    discovered.add(tile)
                    additions.add(tile)

        # expand orthagonally from discovered tiles two iterations ago
        for x, y in iteration_tiles.get(iteration - 2, []):
            for dx, dy in DIAGONALS:
                tile = (x + dx, y + dy)

                if tile not in discovered:
                    discovered.add(tile)
                    additions.add(tile)

        iteration_tiles[iteration + 1].extend(additions)
        active.update(additions)

        iteration += 1

    return dict(intensity_map)
