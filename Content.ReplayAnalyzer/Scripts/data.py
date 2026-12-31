import json
import sqlite3
from itertools import chain

import numpy as np

FACTIONS = ("alpha", "bravo", "charlie", "delta", "echo", "foxtrot", "intel",
            "military police", "marine", "xeno", "survivor", "other")
SQUADS = {f"Squad{n.title()}": n for n in ("alpha", "bravo", "charlie", "delta", "echo", "foxtrot", "intel")}
SQUADS["SquadMP"] = "military police"
MP_JOBS = ("MilitaryPolice", "ChiefMP", "MilitaryWarden")
STATE_TYPES = "type IN ('MobStateComponent_AutoState', 'SquadMemberComponent_AutoState', 'OriginalRoleComponent_AutoState')"


INDEXES = """
CREATE INDEX IF NOT EXISTS viewer_movement ON movement
    (replay, entity, seconds, grid, x, y, faction, player, character, prototype);
DROP INDEX IF EXISTS viewer_mobstate;
CREATE INDEX IF NOT EXISTS viewer_states ON components (replay, entity, seconds, type, data)
    WHERE type IN ('MobStateComponent_AutoState', 'SquadMemberComponent_AutoState', 'OriginalRoleComponent_AutoState');
"""


def build_indexes(path):
    try:
        db = sqlite3.connect(f"file:{path}?mode=rw", uri=True)
        print("Checking indexes...", flush=True)
        db.executescript(INDEXES)
        db.close()
    except sqlite3.OperationalError as e:
        print(f"Could not add indexes, loading will be slower: {e}")


def read_grid(db, replay, grid):
    """load a grid as numpy arrays keyed by body/ent and time"""
    visitors = "replay = ? AND entity IN (SELECT entity FROM movement WHERE replay = ? AND grid = ?)"
    args = (replay, replay, grid)
    # only numbers because fetching strings is sloooow
    cursor = db.execute(
        f"SELECT entity, seconds, x, y, grid FROM movement WHERE {visitors} ORDER BY entity, seconds", args)
    values = np.fromiter(chain.from_iterable(cursor), dtype=float).reshape(-1, 5)
    if not len(values):
        return None
    entity, t, x, y, on_grid = (values[:, i].copy() for i in range(5))
    ids, index = np.unique(entity, return_inverse=True)
    track = {int(e): i for i, e in enumerate(ids)}

    # names extracted from each entity's latest sample
    details = {track[e]: rest for e, _, *rest in db.execute(
        f"SELECT entity, max(seconds), faction, character, prototype FROM movement WHERE {visitors} "
        "GROUP BY entity", args)}
    # remember OOC names / players
    owners = {track[e]: name for e, name in db.execute(
        f"SELECT entity, max(player) FROM movement WHERE {visitors} GROUP BY entity", args) if name}

    times = np.unique(t)
    step = float(np.median(np.diff(times))) if len(times) > 1 else 1.0
    end = db.execute("SELECT max(seconds) FROM movement WHERE replay = ?", (replay,)).fetchone()[0]
    span = end + 10 * step
    deleted = dict(db.execute(
        "SELECT entity, deleted FROM entities WHERE replay = ? AND deleted IS NOT NULL", (replay,)))
    states, category, jobs = read_states(db, replay, track, [details[i][0] for i in range(len(ids))])
    data = sample_arrays(t, x, y, index, on_grid == grid, on_grid, step, span)
    data.update(body_fields(ids, details, owners, category, jobs, deleted))
    data.update(death_arrays(states, span))
    data["end"] = end
    data["masks"] = {f: np.array(category)[index] == f for f in FACTIONS}
    data["player"] = np.isin(index, list(owners))
    return data


def sample_arrays(t, x, y, index, here, on_grid, step, span):
    same_body = np.diff(index) == 0
    same_grid = np.diff(on_grid) == 0
    no_gap = np.diff(t) <= 2.5 * step
    no_teleport = np.hypot(np.diff(x), np.diff(y)) < 20 * max(step, 1)
    link = np.zeros(len(t), dtype=bool)
    link[:-1] = same_body & same_grid & no_gap & no_teleport

    by_time = np.argsort(t, kind="stable")
    return {
        "t": t,
        "x": x,
        "y": y,
        "index": index,
        "here": here,
        "link": link,
        "step": step,
        "span": span,
        "key": index * span + t,
        "by_time": by_time,
        "sorted_t": t[by_time],
    }


def body_fields(ids, details, owners, category, jobs, deleted):
    bodies = range(len(ids))
    characters = [details[i][1] for i in bodies]
    prototypes = [details[i][2] for i in bodies]
    info = [
        f"{characters[i]}\n{owners.get(i, '(no player)')}\n{category[i]}\n{prototypes[i]}"
        for i in bodies
    ]
    return {
        "ids": ids.astype(int),
        "tracks": np.arange(len(ids)),
        "players": [owners.get(i) for i in bodies],
        "category": category,
        "jobs": [jobs.get(i) for i in bodies],
        "prototypes": prototypes,
        "info": info,
        "names": sorted(set(characters) | set(owners.values())),
        "deleted": np.array([deleted.get(int(e), np.inf) for e in ids]),
    }


def death_arrays(states, span):
    return {
        "state_key": np.array([body * span + at for body, at, _ in states]),
        "state_body": np.array([body for body, _, _ in states], dtype=int),
        "dead": np.array([dead for _, _, dead in states], dtype=bool),
    }


def read_states(db, replay, track, factions):
    """returns state changes plus each body's faction + squad"""
    deaths, squads, jobs = [], {}, {}
    rows = db.execute(
        f"SELECT entity, seconds, type, data FROM components WHERE replay = ? AND {STATE_TYPES} "
        "ORDER BY entity, seconds", (replay,))
    for entity, seconds, kind, data in rows:
        if entity not in track:
            continue
        body, value = track[entity], json.loads(data)
        if kind.startswith("MobState"):
            deaths.append((body, seconds, value.get("CurrentState") == "Dead"))
        elif kind.startswith("SquadMember"):
            squads[body] = value.get("Squad")  # later rows overwrite earlier ones
        else:
            job = value.get("Job")
            jobs[body] = (job.get("Id") if isinstance(job, dict) else job) or ""

    squad_prototypes = dict(db.execute(
        "SELECT entity, prototype FROM entities WHERE replay = ? AND prototype LIKE 'Squad%'", (replay,)))
    for body, faction in enumerate(factions):
        if faction != "marine":
            continue
        if any(title in jobs.get(body, "") for title in MP_JOBS):
            factions[body] = "military police"
        else:
            factions[body] = SQUADS.get(squad_prototypes.get(squads.get(body)), "marine")
    return sorted(deaths), factions, jobs
