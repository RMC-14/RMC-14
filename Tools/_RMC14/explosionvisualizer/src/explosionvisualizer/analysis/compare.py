from math import sqrt
from typing import TypeAlias


Coordinate: TypeAlias = tuple[int, int]
ExplosionField: TypeAlias = dict[Coordinate, float]


# damage-per-intensity conversion factors 
CM_DAMAGE_SCALE = 1
RMC_DAMAGE_SCALE = 10


def diff(
    first: ExplosionField,
    second: ExplosionField,
    first_scale: float = 1,
    second_scale: float = 1,
) -> ExplosionField:
    """
    Calculates the damage difference between two explosions.
    """

    coords = set(first) | set(second)

    return {
        coord: (
            first.get(coord, 0) * first_scale
            - second.get(coord, 0) * second_scale
        )
        for coord in coords
    }


def score(
    first: ExplosionField,
    second: ExplosionField,
    first_scale: float = 1,
    second_scale: float = 1,
) -> float:
    """Calculate the RMSE between two explosions."""

    differences = diff(
        first,
        second,
        first_scale,
        second_scale,
    )

    if not differences:
        return 0.0

    squared_error = sum(
        difference ** 2
        for difference in differences.values()
    )

    return sqrt(squared_error / len(differences))
