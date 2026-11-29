
from itertools import product

from explosionvisualizer.analysis.compare import (
    score,
    CM_DAMAGE_SCALE,
    RMC_DAMAGE_SCALE,
)
from explosionvisualizer.simulation.rmc import explosion_flood


def _linspace(start, stop, count):
    if count <= 1:
        return [start]

    step = (stop - start) / (count - 1)

    return [
        start + step * i
        for i in range(count)
    ]


def search(
    cm_field,
    total_values,
    slope_values,
    max_intensity,
    cm_damage_scale=CM_DAMAGE_SCALE,
    rmc_damage_scale=RMC_DAMAGE_SCALE,
):
    best = None

    for total, slope in product(total_values, slope_values):
        rmc_field = explosion_flood(
            total_intensity=total,
            slope=slope,
            max_intensity=max_intensity,
        )

        rmse = score(
            cm_field,
            rmc_field,
            cm_damage_scale,
            rmc_damage_scale,
        )

        if best is None or rmse < best["rmse"]:
            best = {
                "rmse": rmse,
                "total_intensity": total,
                "slope": slope,
                "max_intensity": max_intensity,
            }

    return best


def optimize(
    cm_field,
    cm_params,
    initial_params,
    total_bounds=(0.5, 1.5),
    slope_bounds=(0.1, 1.5),
    coarse_samples=10,
    fine_samples=20,
    cm_damage_scale=CM_DAMAGE_SCALE,
    rmc_damage_scale=RMC_DAMAGE_SCALE,
):
    """Optimize RMC parameters against a CM explosion."""

    max_intensity = (
        cm_params["initial_power"]
        * cm_damage_scale
        / rmc_damage_scale
    )

    # derive search bounds from initial parameters
    total_min = initial_params["total_intensity"] * total_bounds[0]
    total_max = initial_params["total_intensity"] * total_bounds[1]

    slope_min = initial_params["slope"] * slope_bounds[0]
    slope_max = initial_params["slope"] * slope_bounds[1]

    if coarse_samples < 2:
        raise ValueError("coarse_samples must be at least 2.")

    if fine_samples < 2:
        raise ValueError("fine_samples must be at least 2.")

    total_values = _linspace(total_min, total_max, coarse_samples)
    slope_values = _linspace(slope_min, slope_max, coarse_samples)

    print("Starting coarse optimization...")

    best = search(
        cm_field,
        total_values,
        slope_values,
        max_intensity,
        cm_damage_scale,
        rmc_damage_scale,
    )

    print(f"Best coarse result: {best}")

    # derive search bounds for fine search from coarse search results
    total_step = total_values[1] - total_values[0]
    slope_step = slope_values[1] - slope_values[0]

    total_values = _linspace(
        max(total_min, best["total_intensity"] - total_step),
        min(total_max, best["total_intensity"] + total_step),
        fine_samples,
    )

    slope_values = _linspace(
        max(slope_min, best["slope"] - slope_step),
        min(slope_max, best["slope"] + slope_step),
        fine_samples,
    )

    print("Starting fine optimization...")

    best = search(
        cm_field,
        total_values,
        slope_values,
        max_intensity,
        cm_damage_scale,
        rmc_damage_scale,
    )

    print(f"\nFinal best: {best}")

    params = {
        "total_intensity": best["total_intensity"],
        "slope": best["slope"],
        "max_intensity": max_intensity,
    }

    return params, best["rmse"]
