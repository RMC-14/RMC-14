#!/usr/bin/env python3
import argparse
import shutil
import sqlite3
import subprocess
import tempfile
from pathlib import Path

import numpy as np
import pyqtgraph as pg
from pyqtgraph.Qt import QtCore, QtGui, QtWidgets

from data import SQUADS, build_indexes, read_grid
from follow import Follow
from icons import IconLayer, IconLibrary

COLORS = {
    "alpha": "#ff2a2a", "bravo": "#ffe12b", "charlie": "#a64dff", "delta": "#2f6bff",
    "echo": "#12c2b0", "foxtrot": "#b9854f", "intel": "#1b7a32", "military police": "#8b0000",
    "marine": "#ff9a1f",  # marines not in a squad listed above
    "xeno": "#ff3fd0", "survivor": "#7dff7a", "other": "#aaaaaa",
}
class Viewer(QtWidgets.QMainWindow):
    def __init__(self, args):
        super().__init__()
        build_indexes(args.db)
        self.db = sqlite3.connect(f"file:{args.db}?mode=ro", uri=True)
        self.cache = {}  # (replay, grid) -> loaded arrays
        self.following, self.switching = None, False
        self.args, self.time, self.data = args, 0.0, None

        print("Loading icons...", flush=True)
        self.library = IconLibrary(args.resources)
        self.use_game_colors()
        self.build_plot()
        self.build_controls()
        self.connect_signals()

        self.elapsed = QtCore.QElapsedTimer()
        self.timer = QtCore.QTimer(interval=33, timeout=self.tick)  # about 30 fps
        self.load_grids()

    def use_game_colors(self):
        """Swap the fallback colors for the game's own, wherever it defines one."""
        for prototype, faction in SQUADS.items():
            COLORS[faction] = self.library.squad_color(prototype) or COLORS[faction]
        for department, faction in (("CMXeno", "xeno"), ("CMSurvivor", "survivor")):
            COLORS[faction] = self.library.department_color(department) or COLORS[faction]

    def body_color(self, faction, job):
        """Marines without a squad get their department's color. Everyone else keeps their group's."""
        if faction == "marine":
            return self.library.job_color(job) or COLORS[faction]
        return COLORS[faction]

    def build_plot(self):
        self.plot = pg.PlotWidget()
        self.plot.setAspectLocked(True)
        # the default zooms too slowly
        self.plot.plotItem.vb.state["wheelScaleFactor"] = -0.25

        if self.args.image:
            self.add_map_image()

        self.trails, self.dots, self.corpses = {}, {}, {}
        outline = pg.mkPen("#dddddd", width=0.7)  # so dark colors show up on black
        cross = pg.mkPen("w", width=0.5)
        for faction, color in COLORS.items():
            self.trails[faction] = pg.PlotCurveItem(pen=pg.mkPen(color, width=1))
            self.corpses[faction] = pg.ScatterPlotItem(size=11, symbol="x", brush=color, pen=cross)
            self.dots[faction] = pg.ScatterPlotItem(size=9, brush=color, pen=outline)
            # living icons show above deads
            for item in (self.trails[faction], self.corpses[faction], self.dots[faction]):
                self.plot.addItem(item)

        self.ring = pg.ScatterPlotItem(size=30, brush=None, pen=pg.mkPen("w", width=2))
        self.ring.setZValue(12)
        self.plot.addItem(self.ring, ignoreBounds=True)
        self.icons = IconLayer()
        self.plot.addItem(self.icons, ignoreBounds=True)
        for crosses in self.corpses.values():
            crosses.setZValue(11)  # keep the X visible over a corpse's icon

    def add_map_image(self):
        from matplotlib.image import imread

        pixels = imread(self.args.image)
        left, bottom = map(float, self.args.origin.split(","))
        height, width = pixels.shape[:2]
        image = pg.ImageItem(pixels[::-1], axisOrder="row-major", autoDownsample=True)
        image.setRect(QtCore.QRectF(left, bottom, width / 32, height / 32))  # 32 px per tile
        self.plot.addItem(image)

    def build_controls(self):
        self.replay_box = QtWidgets.QComboBox()
        for replay_id, name in self.db.execute("SELECT id, name FROM replays ORDER BY id DESC"):
            self.replay_box.addItem(name, replay_id)
        self.grid_box = QtWidgets.QComboBox()
        self.speed_box = QtWidgets.QComboBox()
        for speed in (1, 2, 5, 10, 30, 60):
            self.speed_box.addItem(f"{speed}x", speed)
        self.speed_box.setCurrentIndex(3)

        self.players_only = QtWidgets.QCheckBox("players only")
        self.show_icons = QtWidgets.QCheckBox("job icons", checked=True)
        self.trail = QtWidgets.QSpinBox(maximum=36000, value=30, suffix=" s trail")
        self.play = QtWidgets.QPushButton("Play", checkable=True)
        self.slider = QtWidgets.QSlider(QtCore.Qt.Orientation.Horizontal)
        self.clock = QtWidgets.QLabel()
        self.export_button = QtWidgets.QPushButton("Export video")
        self.unfollow = QtWidgets.QPushButton(visible=False)
        self.build_search()

        top = QtWidgets.QHBoxLayout()
        for widget in (self.replay_box, self.grid_box, self.players_only, self.show_icons, self.trail):
            top.addWidget(widget)
        top.addStretch()
        top.addWidget(self.unfollow)
        top.addWidget(self.export_button)

        bottom = QtWidgets.QHBoxLayout()
        bottom.addWidget(self.play)
        bottom.addWidget(self.speed_box)
        bottom.addWidget(self.slider, 1)
        bottom.addWidget(self.clock)

        body = QtWidgets.QWidget()
        layout = QtWidgets.QVBoxLayout(body)
        layout.addLayout(top)
        layout.addLayout(self.build_faction_boxes())
        layout.addWidget(self.search)
        layout.addWidget(self.plot, 1)
        layout.addLayout(bottom)
        self.setCentralWidget(body)

    def build_search(self):
        self.search = QtWidgets.QLineEdit(
            placeholderText="Search character, player, squad or prototype (Enter to jump)")
        self.search.setClearButtonEnabled(True)
        completer = QtWidgets.QCompleter(self.search)
        completer.setFilterMode(QtCore.Qt.MatchFlag.MatchContains)
        completer.setCaseSensitivity(QtCore.Qt.CaseSensitivity.CaseInsensitive)
        completer.setModel(QtCore.QStringListModel(completer))
        self.search.setCompleter(completer)

    def build_faction_boxes(self):
        row = QtWidgets.QHBoxLayout()
        self.checks = {}
        for faction, color in COLORS.items():
            swatch = QtGui.QPixmap(12, 12)
            swatch.fill(QtGui.QColor(color))
            box = QtWidgets.QCheckBox(faction, checked=True)
            box.setIcon(QtGui.QIcon(swatch))
            self.checks[faction] = box
            row.addWidget(box)
        row.addStretch()
        return row

    def connect_signals(self):
        for box in (*self.checks.values(), self.players_only, self.show_icons):
            box.toggled.connect(self.draw)
        self.trail.valueChanged.connect(self.draw)
        self.search.textChanged.connect(self.draw)
        self.search.returnPressed.connect(self.jump)
        self.replay_box.currentIndexChanged.connect(self.load_grids)
        self.grid_box.currentIndexChanged.connect(self.load_movement)
        self.slider.valueChanged.connect(self.seek)
        self.play.toggled.connect(self.toggle)
        self.export_button.clicked.connect(self.ask_export)
        self.plot.scene().sigMouseMoved.connect(self.hover)

        self.plot.scene().sigMouseClicked.connect(self.click)
        self.unfollow.clicked.connect(self.stop_following)
        # choosing a replay or grid ends the follow
        self.replay_box.activated.connect(self.stop_following)
        self.grid_box.activated.connect(self.stop_following)

        view = self.plot.plotItem.vb
        view.sigRangeChangedManually.connect(self.center_camera)  # stay centered while zooming
        view.sigRangeChanged.connect(self.resize_dots)
        shortcuts = {
            "Space": self.play.toggle,
            "Escape": self.stop_following,
            "Ctrl+F": self.search.setFocus,
            "F": self.plot.autoRange,
            "+": lambda: view.scaleBy((0.6, 0.6)),
            "=": lambda: view.scaleBy((0.6, 0.6)),
            "-": lambda: view.scaleBy((1 / 0.6, 1 / 0.6)),
        }
        for keys, action in shortcuts.items():
            QtGui.QShortcut(QtGui.QKeySequence(keys), self, action)

    def load_grids(self):
        self.grid_box.blockSignals(True)
        self.grid_box.clear()
        rows = self.db.execute("SELECT grid, name, samples FROM grids WHERE replay = ? ORDER BY samples DESC",
                               (self.replay_box.currentData(),))
        for grid, name, samples in rows:
            self.grid_box.addItem(f"{name or 'grid'} ({grid})", grid)
        self.grid_box.blockSignals(False)
        self.load_movement()

    def load_grid(self, replay, grid):
        data = read_grid(self.db, replay, grid)
        if data is None:
            return None
        bodies = range(len(data["ids"]))
        data["icons"] = [self.library.pixmap(data["jobs"][i], data["prototypes"][i]) for i in bodies]
        colors = [self.body_color(data["category"][i], data["jobs"][i]) for i in bodies]
        data["brushes"] = np.array([pg.mkBrush(c) for c in colors], dtype=object)
        return data

    def load_movement(self):
        key = (self.replay_box.currentData(), self.grid_box.currentData())
        for item in (*self.trails.values(), *self.dots.values(), *self.corpses.values()):
            item.setData([], [])
        if key not in self.cache:
            QtWidgets.QApplication.setOverrideCursor(QtCore.Qt.CursorShape.WaitCursor)
            try:
                self.cache[key] = self.load_grid(*key)
            finally:
                QtWidgets.QApplication.restoreOverrideCursor()
        self.data = self.cache[key]
        if self.data is None:
            return
        t, end = self.data["t"], self.data["end"]
        self.search.completer().model().setStringList(self.data["names"])
        self.slider.blockSignals(True)
        self.slider.setRange(int(t.min() * 10), int(end * 10))
        self.slider.setValue(int(t.min() * 10))
        self.slider.blockSignals(False)
        self.time = float(t.min())
        self.draw()
        self.plot.autoRange()
        self.resize_dots()

    def draw(self):
        d = self.data
        if d is None:
            return
        t, x, y, now = d["t"], d["x"], d["y"], self.time

        # find every body's latest sample
        last = np.searchsorted(d["key"], d["tracks"] * d["span"] + now, side="right") - 1
        alive = (last >= 0) & (d["index"][last] == d["tracks"])
        # keep showing a body until it moves to another grid or is deleted/gibbed
        alive &= d["here"][last] & (now < d["deleted"])
        last = last[alive]
        following = np.minimum(last + 1, len(t) - 1)
        # lerp towards the next sample so movement looks smooth
        part = np.where(d["link"][last], (now - t[last]) / np.maximum(t[following] - t[last], 1e-9), 0)
        px = x[last] + (x[following] - x[last]) * part
        py = y[last] + (y[following] - y[last]) * part

        dead = np.zeros(len(d["tracks"]), dtype=bool)
        if len(d["dead"]):
            latest = np.searchsorted(d["state_key"], d["tracks"] * d["span"] + now, side="right") - 1
            dead = (latest >= 0) & (d["state_body"][latest] == d["tracks"]) & d["dead"][latest]
        dead = dead[alive]

        self.positions = (d["index"][last], px, py)

        # trail shit
        low = np.searchsorted(d["sorted_t"], now - self.trail.value(), side="left")
        high = np.searchsorted(d["sorted_t"], now, side="right")
        window = np.sort(d["by_time"][low:high])
        self.visible = (np.empty(0), np.empty(0), [])
        shown_x, shown_y, shown_rows = [], [], []
        text = self.search.text().strip().lower()
        match = np.array([text in info.lower() for info in d["info"]], dtype=bool)
        for faction in COLORS:
            on = self.checks[faction].isChecked()
            mine = d["masks"][faction]
            heads = mine[last] & on & match[d["index"][last]]
            if self.players_only.isChecked():
                heads &= d["player"][last]
            for layer, chosen in ((self.dots, heads & ~dead), (self.corpses, heads & dead)):
                brushes = d["brushes"][d["index"][last[chosen]]]
                layer[faction].setData(px[chosen], py[chosen], brush=list(brushes))
            shown_x.append(px[heads])
            shown_y.append(py[heads])
            shown_rows.extend(last[heads])

            sel = window[mine[window] & d["here"][window]] if on else window[:0]
            if self.players_only.isChecked():
                sel = sel[d["player"][sel]]
            sel = sel[match[d["index"][sel]]]
            connect = d["link"][sel].copy()
            connect[:-1] &= np.diff(sel) == 1
            self.trails[faction].setData(x[sel], y[sel], connect=connect.astype(np.int32))
        self.visible = (np.concatenate(shown_x), np.concatenate(shown_y), shown_rows)
        points = []
        if self.show_icons.isChecked():
            for x_pos, y_pos, row in zip(*self.visible):
                pixmap = d["icons"][d["index"][row]]
                if pixmap is not None:
                    points.append((x_pos, y_pos, pixmap))
        self.icons.set_points(points)
        self.update_follow()
        self.clock.setText(f"{int(now) // 3600:02}:{int(now) // 60 % 60:02}:{int(now) % 60:02}")

    def ask_export(self):
        if self.data is None:
            return
        if not shutil.which("ffmpeg"):
            QtWidgets.QMessageBox.warning(self, "Export video", "ffmpeg is not installed.")
            return
        self.play.setChecked(False)
        left = self.slider.maximum() / 10 - self.time
        minutes, ok = QtWidgets.QInputDialog.getDouble(
            self, "Export video", "ingame minutes to record, starting from the current position:",
            left / 60, 0.1, max(left / 60, 0.1), 1)
        if not ok:
            return
        path, _ = QtWidgets.QFileDialog.getSaveFileName(self, "Export video", "replay.mp4", "MP4 video (*.mp4)")
        if path:
            self.export(path, minutes * 60)

    def export(self, path, length, fps=30):
        start, speed = self.time, self.speed_box.currentData()
        frames = max(1, int(min(length, self.slider.maximum() / 10 - start) / speed * fps))
        progress = QtWidgets.QProgressDialog("Rendering...", "Cancel", 0, frames, self)
        progress.setWindowModality(QtCore.Qt.WindowModality.WindowModal)
        progress.setMinimumDuration(0)

        with tempfile.TemporaryFile() as errors:
            ffmpeg = subprocess.Popen(
                ["ffmpeg", "-y", "-loglevel", "error", "-f", "image2pipe", "-framerate", str(fps),
                 "-c:v", "mjpeg", "-i", "-", "-vf", "pad=ceil(iw/2)*2:ceil(ih/2)*2",
                 "-c:v", "libx264", "-pix_fmt", "yuv420p", path],
                stdin=subprocess.PIPE, stderr=errors)
            try:
                for frame in range(frames):
                    if progress.wasCanceled():
                        break
                    self.time = start + frame * speed / fps
                    self.draw()
                    self.plot.setTitle(self.clock.text())  # so that the video shows the game time
                    buffer = QtCore.QBuffer()
                    buffer.open(QtCore.QIODevice.OpenModeFlag.WriteOnly)
                    self.plot.grab().save(buffer, "JPG", 95)
                    ffmpeg.stdin.write(bytes(buffer.data()))
                    progress.setValue(frame + 1)
                    QtWidgets.QApplication.processEvents()
                ffmpeg.stdin.close()
            except BrokenPipeError:
                pass  # ffmpeg quit
            failed = ffmpeg.wait() != 0
            errors.seek(0)
            message = errors.read().decode(errors="replace")

        progress.close()
        self.plot.setTitle(None)
        self.time = start
        self.draw()
        if failed:
            QtWidgets.QMessageBox.warning(self, "Export failed", message[-2000:])

    def jump(self):
        if self.data is None or not self.search.text().strip():
            return
        xs, ys, _ = self.visible
        if not len(xs):
            self.statusBar().showMessage("No match on this grid at this time", 4000)
            return
        self.statusBar().showMessage(f"{len(xs)} match(es)", 4000)
        # Show at least 20 tiles, so one result isn’t zoomed in too far.
        width, height = max(np.ptp(xs), 20), max(np.ptp(ys), 20)
        self.plot.setRange(QtCore.QRectF((xs.min() + xs.max() - width) / 2, (ys.min() + ys.max() - height) / 2,
                                         width, height), padding=0.1)

    def resize_dots(self):
        tile = 1 / max(self.plot.plotItem.vb.viewPixelSize()[0], 1e-9)  # pixels per tile
        size = float(np.clip(tile * 0.9, 16, 48))
        self.icons.size = size * 0.8  # leaves a ring of squad color around the icon
        self.icons.update()
        for item in (*self.dots.values(), *self.corpses.values()):
            item.setSize(size)

    def seek(self, value):
        self.time = value / 10
        self.draw()

    def toggle(self, playing):
        self.play.setText("Pause" if playing else "Play")
        if playing:
            self.elapsed.start()
            self.timer.start()
        else:
            self.timer.stop()

    def tick(self):
        self.time += self.elapsed.restart() / 1000 * self.speed_box.currentData()
        end = self.slider.maximum() / 10
        if self.time >= end:
            self.time = end
            self.play.setChecked(False)
        self.slider.blockSignals(True)
        self.slider.setValue(int(self.time * 10))
        self.slider.blockSignals(False)
        self.draw()

    def body_under(self, position):
        if self.data is None:
            return None
        xs, ys, rows = self.visible
        if not len(rows):
            return None
        view = self.plot.plotItem.vb
        point = view.mapSceneToView(position)
        reach = max(10, self.icons.size / 2) * view.viewPixelSize()[0]
        distance = np.hypot(xs - point.x(), ys - point.y())
        nearest = int(distance.argmin())
        return self.data["index"][rows[nearest]] if distance[nearest] <= reach else None

    def hover(self, position):
        body = self.body_under(position)
        if body is None:
            QtWidgets.QToolTip.hideText()
        else:
            QtWidgets.QToolTip.showText(QtGui.QCursor.pos(), self.data["info"][body])

    def click(self, event):
        if not event.double():
            return
        body = self.body_under(event.scenePos())
        if body is None:
            return
        event.accept()
        self.follow(int(body))

    def follow(self, body):
        self.following = Follow(self.db, self.replay_box.currentData(), self.data["players"][body],
                                int(self.data["ids"][body]))
        self.unfollow.setText(f"Stop following {self.following.name} (Esc)")
        self.unfollow.setVisible(True)
        # zoom in if the whole map is showing
        view = self.plot.plotItem.vb
        if view.viewRect().width() > 60:
            factor = 40 / view.viewRect().width()
            view.scaleBy((factor, factor))
        self.draw()

    def stop_following(self):
        self.following = None
        self.ring.setData([], [])
        self.unfollow.setVisible(False)

    def update_follow(self):
        if self.following is None or self.switching:
            return
        body, grid = self.following.where(self.time)
        if grid != self.grid_box.currentData():
            self.switch_grid(grid)
            return
        self.center_camera()

    def center_camera(self):
        if self.following is None or self.data is None:
            return
        body, _ = self.following.where(self.time)
        bodies, px, py = self.positions
        found = np.flatnonzero(self.data["ids"][bodies] == body)
        if not len(found):
            self.ring.setData([], [])
            return
        x, y = px[found[0]], py[found[0]]
        self.ring.setData([x], [y])
        view = self.plot.plotItem.vb
        center = view.viewRect().center()
        view.translateBy((x - center.x(), y - center.y()))

    def switch_grid(self, grid):
        # follow onto another grid without losing zoom or time
        row = self.grid_box.findData(grid)
        if row < 0:
            return
        now, view = self.time, self.plot.plotItem.vb
        area = view.viewRect()
        self.switching = True
        self.grid_box.setCurrentIndex(row)  # loads the grid
        view.setRange(area, padding=0)
        self.time = now
        self.slider.blockSignals(True)
        self.slider.setValue(int(now * 10))
        self.slider.blockSignals(False)
        self.switching = False
        self.draw()


def main():
    p = argparse.ArgumentParser()
    p.add_argument("db", nargs="?", default="replays.db")
    p.add_argument("--resources", default=Path(__file__).resolve().parent.parent.parent / "Resources",
                   help="the game's Resources folder to pull icons from")
    p.add_argument("--image", help="map render, 32 px per tile")
    p.add_argument("--origin", default="0,0", help="coordinates of the image's bottom-left corner")
    app = QtWidgets.QApplication([])
    viewer = Viewer(p.parse_args())
    viewer.resize(1200, 850)
    viewer.show()
    app.exec()


if __name__ == "__main__":
    main()
