# RMC Explosion Visualizer

A tool for simulating, visualizing, and comparing explosion damage propagation between CM and RMC.

The tool can generate explosion damage fields, visualize them as heatmaps, compare damage distributions, and optimize RMC explosion parameters to approximate CM explosion behavior.

## Installation

Requires Python 3.10 or newer.

Install the project in editable mode:

```
python -m pip install -e .
```

This installs the required dependencies and registers the `rmcexplosionvisualizer` command.

### Dependencies

- NumPy
- Matplotlib

## Usage

The tool provides several commands:

```
rmcexplosionvisualizer <command> [options]
```

Display general help:

```
rmcexplosionvisualizer --help
```

Display help for a specific command:

```
rmcexplosionvisualizer run --help
rmcexplosionvisualizer diff --help
```

Alternatively, run the package directly through Python:

```
py -m explosionvisualizer --help
```

## Commands

### `run`

Runs the complete comparison and optimization pipeline.

This generates:
1. A CM explosion
2. The original RMC explosion
3. An optimized RMC explosion based on the CM simulation
4. A CM vs. optimized RMC damage comparison
5. A comparison showing the difference between the original and new RMC explosions

Example:

```
rmcexplosionvisualizer run
```

Customize the simulation parameters:

```
rmcexplosionvisualizer run \
    --cm-power 600 \
    --cm-falloff 30 \
    --cm-shape LINEAR \
    --rmc-total 50000 \
    --rmc-slope 10 \
    --rmc-max 90
```

### `cm`

Generates and visualizes a CM explosion.

```
rmcexplosionvisualizer cm
```

Available parameters:

| Parameter | Default | Description |
|---|---:|---|
| `--cm-power` | 600 | Initial explosion power. |
| `--cm-falloff` | 30 | Damage reduction per step. |
| `--cm-shape` | `LINEAR` | Falloff calculation shape. |

Available falloff shapes:

- `LINEAR`
- `EXPONENTIAL`
- `EXPONENTIAL_HALF`

### `rmc`

Generates and visualizes an RMC explosion.

```
rmcexplosionvisualizer rmc
```

Available parameters:

| Parameter | Default | Description |
|---|---:|---|
| `--rmc-total` | 50000 | Total explosion intensity. |
| `--rmc-slope` | 10 | Intensity falloff slope. |
| `--rmc-max` | 90 | Maximum intensity per tile. |

### `optimize`

Optimizes RMC explosion parameters to approximate a CM explosion.

```
rmcexplosionvisualizer optimize
```

The optimizer searches for RMC parameters that minimize the root mean square error (RMSE) between the CM and RMC damage fields.

The maximum RMC intensity is pinned to ten times the CM initial power.

CM and RMC parameters can be supplied just as with the `run` command:

```
rmcexplosionvisualizer optimize \
    --cm-power 600 \
    --cm-falloff 30 \
    --rmc-total 50000 \
    --rmc-slope 10
```

### `diff`

Compares two explosion damage fields and visualizes their differences.

Two comparison modes are supported.

#### CM vs. RMC

```
rmcexplosionvisualizer diff cm-rmc
```

Example with custom parameters:

```
rmcexplosionvisualizer diff cm-rmc \
    --cm-power 600 \
    --cm-falloff 30 \
    --rmc-total 50000 \
    --rmc-slope 10 \
    --rmc-max 6000
```

#### RMC vs. RMC

```
rmcexplosionvisualizer diff rmc-rmc
```

Each simulation has its own parameters, prefixed with `first` and `second`:

```
rmcexplosionvisualizer diff rmc-rmc \
    --first-total 50000 \
    --first-slope 10 \
    --first-max 6000 \
    --second-total 60000 \
    --second-slope 12 \
    --second-max 6000
```

## Difference Heatmaps

Difference heatmaps use the convention:

```text
Difference = First Explosion - Second Explosion
```

- Positive: The first explosion deals more damage.
- Negative: The second explosion deals more damage.
- Zero: Both explosions deal equal damage at that position.

CM and RMC damage values are scaled during comparisons by default:

| Simulation | Damage scale |
|---|---:|
| CM | 1 |
| RMC | 10 |