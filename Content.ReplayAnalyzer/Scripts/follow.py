import numpy as np


class Follow:
    """keeps the camera on one player as they change bodies and grids. if no player, follows just the body"""

    def __init__(self, db, replay, player, body):
        self.db, self.replay = db, replay
        self.player, self.body = player, body
        self.name = player or f"body {body}"
        self.tracks = {}
        # which body the player was in over time
        self.bodies = self.timeline("player", player, "entity") if player else None

    def timeline(self, column, value, wanted):
        rows = self.db.execute(
            f"SELECT seconds, {wanted} FROM movement WHERE replay = ? AND {column} = ? ORDER BY seconds",
            (self.replay, value)).fetchall()
        return np.array([r[0] for r in rows]), [r[1] for r in rows]

    @staticmethod
    def at(timeline, now):
        times, values = timeline
        return values[max(np.searchsorted(times, now, side="right") - 1, 0)]

    def where(self, now):
        """the body to attach to and the grid it's on"""
        body = self.at(self.bodies, now) if self.bodies else self.body
        if body not in self.tracks:
            self.tracks[body] = self.timeline("entity", body, "grid")
        return body, self.at(self.tracks[body], now)
