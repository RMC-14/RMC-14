import matplotlib.pyplot as plt
import numpy as np

from explosionvisualizer.analysis.compare import diff


def _build_grid(field):
    """Convert an explosion into a NumPy grid."""

    if not field:
        raise ValueError("Cannot convert an empty explosion.")

    xs = [x for x, y in field]
    ys = [y for x, y in field]

    xmin, xmax = min(xs), max(xs)
    ymin, ymax = min(ys), max(ys)

    grid = np.zeros((ymax - ymin + 1, xmax - xmin + 1))

    for (x, y), value in field.items():
        grid[ymax - y, x - xmin] = value

    return grid, xmin, xmax, ymin, ymax


def _relative_luminance(rgb):
    """Calculate relative luminance of an RGB channel."""

    # what the fuck?
    def linearize(channel):
        if channel <= 0.04045:
            return channel / 12.92
        return ((channel + 0.055) / 1.055) ** 2.4

    r, g, b = (linearize(channel) for channel in rgb)

    return 0.2126 * r + 0.7152 * g + 0.0722 * b


def _annotation_color(value, colormap, norm):
    """Choose whichever of black or white provides better contrast."""

    rgba = colormap(norm(value))
    luminance = _relative_luminance(rgba[:3])

    black_contrast = (luminance + 0.05) / 0.05
    white_contrast = 1.05 / (luminance + 0.05)

    return "black" if black_contrast >= white_contrast else "white"


def _annotate_grid(
    grid,
    cmap="viridis",
    threshold=1,
    vmin=None,
    vmax=None,
):
    norm = plt.Normalize(
        vmin=vmin if vmin is not None else grid.min(),
        vmax=vmax if vmax is not None else grid.max(),
    )

    colormap = plt.get_cmap(cmap)

    for i in range(grid.shape[0]):
        for j in range(grid.shape[1]):
            value = grid[i, j]

            if abs(value) < threshold:
                continue

            color = _annotation_color(value, colormap, norm)

            plt.text(
                j,
                i,
                f"{value:.0f}",
                ha="center",
                va="center",
                fontsize=7,
                color=color,
            )


def _set_ticks(xmin, xmax, ymin, ymax):
    plt.xticks(
        np.arange(xmax - xmin + 1),
        np.arange(xmin, xmax + 1),
    )

    plt.yticks(
        np.arange(ymax - ymin + 1),
        np.arange(ymax, ymin - 1, -1),
    )

    plt.xlabel("X")
    plt.ylabel("Y")


def plot_explosion(
    field,
    title="Explosion Heatmap",
    damage_scale=1,
):
    """Display an explosion as a heatmap."""

    grid, xmin, xmax, ymin, ymax = _build_grid(field)

    grid = grid * damage_scale

    plt.figure(figsize=(8, 8))

    im = plt.imshow(
        grid,
        cmap="viridis",
        origin="upper",
    )

    plt.colorbar(im, label="Raw Explosion Damage")

    _set_ticks(xmin, xmax, ymin, ymax)
    _annotate_grid(grid, cmap="viridis")

    plt.title(title)
    plt.tight_layout()
    plt.show()


def plot_diff(
    first,
    second,
    first_scale=1,
    second_scale=1,
    title="Explosion Diff",
):
    """
    Display the damage difference between two explosions as a heatmap.

    Positive values mean the first explosion deals more damage.
    Negative values mean the second explosion deals more damage.
    """

    differences = diff(
        first,
        second,
        first_scale,
        second_scale,
    )

    grid, xmin, xmax, ymin, ymax = _build_grid(differences)

    vmax = max(np.abs(grid).max(), 1)

    plt.figure(figsize=(8, 8))

    im = plt.imshow(
        grid,
        cmap="RdBu_r",
        origin="upper",
        vmin=-vmax,
        vmax=vmax,
    )

    plt.colorbar(im, label="Raw Explosion Damage")

    _set_ticks(xmin, xmax, ymin, ymax)
    _annotate_grid(
        grid,
        cmap="RdBu_r",
        vmin=-vmax,
        vmax=vmax,
    )

    plt.title(title)
    plt.tight_layout()
    plt.show()
