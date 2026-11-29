
import argparse

from .analysis.compare import CM_DAMAGE_SCALE, RMC_DAMAGE_SCALE
from .pipeline import (
    run,
    cm,
    rmc,
    optimize_rmc,
    diff_cm_rmc,
    diff_rmc_rmc,
)
from .simulation.cm import FalloffShape


def add_cm_arguments(parser, prefix="cm"):
    parser.add_argument(f"--{prefix}-power", type=float, default=600)
    parser.add_argument(f"--{prefix}-falloff", type=float, default=30)
    parser.add_argument(
        f"--{prefix}-shape",
        choices=[shape.name for shape in FalloffShape],
        default="LINEAR",
    )


def add_rmc_arguments(parser, prefix="rmc"):
    parser.add_argument(f"--{prefix}-total", type=float, default=50000)
    parser.add_argument(f"--{prefix}-slope", type=float, default=10)
    parser.add_argument(f"--{prefix}-max", type=float, default=90)


def add_scale_arguments(parser):
    parser.add_argument(
        "--cm-damage-scale",
        type=float,
        default=CM_DAMAGE_SCALE,
    )
    parser.add_argument(
        "--rmc-damage-scale",
        type=float,
        default=RMC_DAMAGE_SCALE,
    )


def get_cm_params(args, prefix="cm"):
    return {
        "initial_power": getattr(args, f"{prefix}_power"),
        "falloff": getattr(args, f"{prefix}_falloff"),
        "shape": FalloffShape[getattr(args, f"{prefix}_shape")],
    }


def get_rmc_params(args, prefix="rmc"):
    return {
        "total_intensity": getattr(args, f"{prefix}_total"),
        "slope": getattr(args, f"{prefix}_slope"),
        "max_intensity": getattr(args, f"{prefix}_max"),
    }


def get_scale_kwargs(args):
    return {
        "cm_damage_scale": args.cm_damage_scale,
        "rmc_damage_scale": args.rmc_damage_scale,
    }


def main():
    parser = argparse.ArgumentParser(
        prog="rmcexplosionvisualizer",
        description="Simulate and compare CM and RMC explosions.",
    )

    subparsers = parser.add_subparsers(dest="command", required=True)

    # full pipeline
    run_parser = subparsers.add_parser(
        "run",
        help="Run the full porting pipeline.",
    )
    add_cm_arguments(run_parser)
    add_rmc_arguments(run_parser)
    add_scale_arguments(run_parser)

    # CM explosion
    cm_parser = subparsers.add_parser(
        "cm",
        help="Generate and plot a CM explosion.",
    )
    add_cm_arguments(cm_parser)
    add_scale_arguments(cm_parser)

    # RMC explosion
    rmc_parser = subparsers.add_parser(
        "rmc",
        help="Generate and plot an RMC explosion.",
    )
    add_rmc_arguments(rmc_parser)
    add_scale_arguments(rmc_parser)

    # optimize RMC parameters
    optimize_parser = subparsers.add_parser(
        "optimize",
        help="Optimize RMC parameters against a CM explosion.",
    )
    add_cm_arguments(optimize_parser)
    add_rmc_arguments(optimize_parser)
    add_scale_arguments(optimize_parser)

    # compare explosions
    diff_parser = subparsers.add_parser(
        "diff",
        help="Compare two explosion simulations.",
    )

    diff_subparsers = diff_parser.add_subparsers(
        dest="diff_mode",
        required=True,
    )

    # CM vs RMC
    cm_rmc_parser = diff_subparsers.add_parser(
        "cm-rmc",
        help="Compare a CM explosion against an RMC explosion.",
    )
    add_cm_arguments(cm_rmc_parser)
    add_rmc_arguments(cm_rmc_parser)
    add_scale_arguments(cm_rmc_parser)

    # RMC vs RMC
    rmc_rmc_parser = diff_subparsers.add_parser(
        "rmc-rmc",
        help="Compare two RMC explosions.",
    )
    add_rmc_arguments(rmc_rmc_parser, "first")
    add_rmc_arguments(rmc_rmc_parser, "second")
    add_scale_arguments(rmc_rmc_parser)

    args = parser.parse_args()
    scales = get_scale_kwargs(args)

    if args.command == "run":
        run(
            get_cm_params(args),
            get_rmc_params(args),
            **scales,
        )

    elif args.command == "cm":
        cm(
            get_cm_params(args),
            cm_damage_scale=scales["cm_damage_scale"],
        )

    elif args.command == "rmc":
        rmc(
            get_rmc_params(args),
            rmc_damage_scale=scales["rmc_damage_scale"],
        )

    elif args.command == "optimize":
        optimize_rmc(
            get_cm_params(args),
            get_rmc_params(args),
            **scales,
        )

    elif args.command == "diff":
        if args.diff_mode == "cm-rmc":
            diff_cm_rmc(
                get_cm_params(args),
                get_rmc_params(args),
                **scales,
            )

        elif args.diff_mode == "rmc-rmc":
            diff_rmc_rmc(
                get_rmc_params(args, "first"),
                get_rmc_params(args, "second"),
                **scales,
            )


if __name__ == "__main__":
    main()
