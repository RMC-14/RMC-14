
from explosionvisualizer.simulation.cm import (
    FalloffShape,
    cell_explosion,
)
from explosionvisualizer.simulation.rmc import explosion_flood
from explosionvisualizer.analysis.optimize import optimize
from explosionvisualizer.analysis.compare import (
    CM_DAMAGE_SCALE,
    RMC_DAMAGE_SCALE,
)
from explosionvisualizer.visualization.heatmaps import (
    plot_explosion,
    plot_diff,
)


def run(
    cm_params: dict,
    rmc_params: dict,
    optimization_kwargs: dict | None = None,
    cm_damage_scale: float = CM_DAMAGE_SCALE,
    rmc_damage_scale: float = RMC_DAMAGE_SCALE,
) -> dict:
    """
    Run the complete CM to RMC explosion porting pipeline.

    Generates the CM explosion, the old RMC explosion, optimizes
    RMC parameters against CM, and compares the baseline and optimized
    RMC explosions.

    Returns all generated fields, optimized parameters, and comparison
    scores.
    """

    optimization_kwargs = optimization_kwargs or {}

    cm_params = cm_params.copy()
    shape = cm_params.get("shape", FalloffShape.LINEAR)

    if isinstance(shape, str):
        cm_params["shape"] = FalloffShape[shape.upper()]

    cm_field = cell_explosion(**cm_params)

    plot_explosion(
        cm_field,
        title="CM Explosion",
        damage_scale=cm_damage_scale,
    )

    old_rmc_field = explosion_flood(**rmc_params)

    plot_explosion(
        old_rmc_field,
        title="Old RMC Explosion",
        damage_scale=rmc_damage_scale,
    )

    optimized_params, optimization_rmse = optimize(
        cm_field,
        cm_params=cm_params,
        initial_params=rmc_params,
        cm_damage_scale=cm_damage_scale,
        rmc_damage_scale=rmc_damage_scale,
        **optimization_kwargs,
    )

    new_rmc_field = explosion_flood(**optimized_params)

    plot_explosion(
        new_rmc_field,
        title="New RMC Explosion",
        damage_scale=rmc_damage_scale,
    )

    plot_diff(
        cm_field,
        new_rmc_field,
        first_scale=cm_damage_scale,
        second_scale=rmc_damage_scale,
        title="CM vs New RMC Diff",
    )

    plot_diff(
        new_rmc_field,
        old_rmc_field,
        first_scale=rmc_damage_scale,
        second_scale=rmc_damage_scale,
        title="Old --> New RMC Delta",
    )

    print("\n=== Results ===")
    print(f"Old RMC parameters: {rmc_params}")
    print(f"Optimized RMC parameters: {optimized_params}")
    print(f"Optimized RMSE: {optimization_rmse:.4f}")

    return {
        "cm": {
            "params": cm_params,
            "field": cm_field,
        },
        "old_rmc": {
            "params": rmc_params.copy(),
            "field": old_rmc_field,
        },
        "new_rmc": {
            "params": optimized_params,
            "field": new_rmc_field,
        },
        "optimization": {
            "rmse": optimization_rmse,
        },
    }


def generate_cm(params: dict) -> dict:
    """Generate a CM explosion field."""

    params = params.copy()
    shape = params.get("shape", FalloffShape.LINEAR)

    if isinstance(shape, str):
        params["shape"] = FalloffShape[shape.upper()]

    return cell_explosion(**params)


def generate_rmc(params: dict) -> dict:
    """Generate an RMC explosion field."""

    return explosion_flood(**params)


def cm(
    params: dict,
    cm_damage_scale: float = CM_DAMAGE_SCALE,
) -> dict:
    """Generate and display a CM explosion."""

    field = generate_cm(params)

    plot_explosion(
        field,
        title="CM Explosion",
        damage_scale=cm_damage_scale,
    )

    return {
        "params": params.copy(),
        "field": field,
    }


def rmc(
    params: dict,
    rmc_damage_scale: float = RMC_DAMAGE_SCALE,
) -> dict:
    """Generate and display an RMC explosion."""

    field = generate_rmc(params)

    plot_explosion(
        field,
        title="RMC Explosion",
        damage_scale=rmc_damage_scale,
    )

    return {
        "params": params.copy(),
        "field": field,
    }


def optimize_rmc(
    cm_params: dict,
    rmc_params: dict,
    optimization_kwargs: dict | None = None,
    cm_damage_scale: float = CM_DAMAGE_SCALE,
    rmc_damage_scale: float = RMC_DAMAGE_SCALE,
) -> dict:
    """Optimize RMC parameters against a CM explosion."""

    optimization_kwargs = optimization_kwargs or {}

    cm_result = generate_cm(cm_params)

    optimized_params, optimization_rmse = optimize(
        cm_result,
        cm_params=cm_params,
        initial_params=rmc_params,
        cm_damage_scale=cm_damage_scale,
        rmc_damage_scale=rmc_damage_scale,
        **optimization_kwargs,
    )

    optimized_field = generate_rmc(optimized_params)

    print("\n=== Optimization Results ===")
    print(f"Initial RMC parameters: {rmc_params}")
    print(f"Optimized RMC parameters: {optimized_params}")
    print(f"RMSE: {optimization_rmse:.4f}")

    return {
        "cm": {
            "params": cm_params.copy(),
            "field": cm_result,
        },
        "rmc": {
            "params": optimized_params,
            "field": optimized_field,
        },
        "optimization": {
            "rmse": optimization_rmse,
        },
    }


def diff_cm_rmc(
    cm_params: dict,
    rmc_params: dict,
    cm_damage_scale: float = CM_DAMAGE_SCALE,
    rmc_damage_scale: float = RMC_DAMAGE_SCALE,
) -> dict:
    """Compare a CM explosion against an RMC explosion."""

    cm_field = generate_cm(cm_params)
    rmc_field = generate_rmc(rmc_params)

    plot_diff(
        cm_field,
        rmc_field,
        first_scale=cm_damage_scale,
        second_scale=rmc_damage_scale,
        title="CM vs RMC Diff",
    )

    return {
        "cm": {
            "params": cm_params.copy(),
            "field": cm_field,
        },
        "rmc": {
            "params": rmc_params.copy(),
            "field": rmc_field,
        },
    }


def diff_rmc_rmc(
    first_params: dict,
    second_params: dict,
    rmc_damage_scale: float = RMC_DAMAGE_SCALE,
) -> dict:
    """Compare two RMC explosions."""

    first_field = generate_rmc(first_params)
    second_field = generate_rmc(second_params)

    plot_diff(
        first_field,
        second_field,
        first_scale=rmc_damage_scale,
        second_scale=rmc_damage_scale,
        title="First RMC vs Second RMC Diff",
    )

    return {
        "first": {
            "params": first_params.copy(),
            "field": first_field,
        },
        "second": {
            "params": second_params.copy(),
            "field": second_field,
        },
    }
