from collections import deque
from enum import Enum
import math


class FalloffShape(Enum):
    LINEAR = 0
    EXPONENTIAL = 1
    EXPONENTIAL_HALF = 2


CARDINALS = [
    (1, 0),
    (-1, 0),
    (0, 1),
    (0, -1),
]

DIAGONALS = [
    (1, 1),
    (1, -1),
    (-1, 1),
    (-1, -1),
]

ALL_DIRS = CARDINALS + DIAGONALS


def next_falloff(
    falloff: float,
    distance: float,
    shape: FalloffShape,
) -> float:
    """Calculates the falloff for the next propagation step, if needed."""

    if shape is FalloffShape.LINEAR:
        return falloff

    if shape is FalloffShape.EXPONENTIAL:
        return falloff * (1 + distance)

    if shape is FalloffShape.EXPONENTIAL_HALF:
        return falloff * (1 + 0.5 * distance)

    raise ValueError(f"Invalid falloff shape: {shape}")


def cell_explosion(
    initial_power: float = 300,
    falloff: float = 40,
    shape: FalloffShape = FalloffShape.LINEAR,
) -> dict[tuple[int, int], float]:
    """
    Simulates CM13's cell_explosion.

    Returns a dictionary which maps cartesian coordinates (relative to the explosion's epicenter) to the explosion power at those coordinates.
    """

    queue = deque()
    visited = {}

    # x, y, power, falloff, direction
    queue.append((0, 0, initial_power, falloff, None))

    while queue:
        x, y, power, falloff, direction = queue.popleft()

        # if we've seen this tile before at a higher power, ignore it
        if (x, y) in visited and visited[(x, y)] >= power:
            continue

        visited[(x, y)] = power

        # epicenter spreads in every direction
        if direction is None:
            dirs = ALL_DIRS
        else:
            dx, dy = direction

            # continue forward plus two branches if moving cardinally
            if abs(dx) + abs(dy) == 1:
                if direction == (1, 0):
                    dirs = [(1, 0), (1, 1), (1, -1)]
                elif direction == (-1, 0):
                    dirs = [(-1, 0), (-1, 1), (-1, -1)]
                elif direction == (0, 1):
                    dirs = [(0, 1), (1, 1), (-1, 1)]
                else:
                    dirs = [(0, -1), (1, -1), (-1, -1)]
            else:
                # diagonals continue straight
                dirs = [direction]

        for dx, dy in dirs:
            distance = math.sqrt(2) if dx != 0 and dy != 0 else 1

            # epicenter doesn't lose power initially
            if direction is None:
                cost = 0
            else:
                cost = falloff * distance

            new_power = power - cost
            new_falloff = next_falloff(falloff, distance, shape)

            if new_power <= 0:
                continue

            queue.append((
                x + dx,
                y + dy,
                new_power,
                new_falloff,
                (dx, dy),
            ))

    return visited
