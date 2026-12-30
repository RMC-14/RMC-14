import json
from pathlib import Path

import pyqtgraph as pg
import yaml
from pyqtgraph.Qt import QtCore, QtGui


class Loader(getattr(yaml, "CSafeLoader", yaml.SafeLoader)):
    pass

# we don't care about ! yaml tags for icons
Loader.add_multi_constructor("!", lambda loader, suffix, node: None)


class IconLibrary:
    def __init__(self, resources):
        self.textures = Path(resources) / "Textures"
        self.entities, self.jobs, self.icons, self.cache = {}, {}, {}, {}
        self.departments = {}
        for path in Path(resources, "Prototypes").rglob("*.yml"):
            try:
                documents = yaml.load(path.read_text(encoding="utf-8-sig"), Loader=Loader) or []
            except yaml.YAMLError as e:
                print(f"Skipping {path.name}: {e}")
                continue
            for proto in documents:
                kind, name = proto.get("type"), proto.get("id")
                if kind == "entity":
                    self.entities[name] = proto
                elif kind == "department":
                    self.departments[name] = proto
                elif kind == "job":
                    self.jobs[name] = proto
                elif isinstance(proto.get("icon"), dict):
                    self.icons[name] = proto["icon"]
        if not self.entities:
            print(f"No prototypes found in {resources}, only dots will be shown.")

    def component(self, prototype, kind):
        """a component on an entity prototype"""
        queue, seen = [prototype], set()
        while queue:
            name = queue.pop(0)
            if name in seen or name not in self.entities:
                continue
            seen.add(name)
            entity = self.entities[name]
            for component in entity.get("components") or []:
                if component.get("type") == kind:
                    return component
            parents = entity.get("parent") or []
            queue += [parents] if isinstance(parents, str) else parents
        return {}

    def map_icon(self, prototype):
        component = self.component(prototype, "TacticalMapIcon")
        return [component.get("background"), component["icon"]] if component.get("icon") else []

    def squad_color(self, prototype):
        team = self.component(prototype, "SquadTeam")
        return team.get("accessibleColor") or team.get("color")

    def department_color(self, department):
        return self.departments.get(department, {}).get("color")

    def job_color(self, job):
        for department in self.departments.values():
            if job in (department.get("roles") or []) and department.get("color"):
                return department["color"]
        return None

    def pixmap(self, job, prototype):
        """tacmap icon for a body"""
        key = (job, prototype)
        if key not in self.cache:
            job_icon = self.icons.get(self.jobs.get(job, {}).get("icon"))
            layers = [job_icon] if job_icon else self.map_icon(prototype)
            self.cache[key] = self.compose(layers)
        return self.cache[key]

    def compose(self, layers):
        result = None
        for layer in layers:
            if not isinstance(layer, dict) or "sprite" not in layer:
                continue
            sprite = layer["sprite"].lstrip("/").removeprefix("Textures/")
            folder = self.textures / sprite
            image = QtGui.QPixmap(str(folder / f"{layer['state']}.png"))
            if image.isNull():
                continue
            size = json.loads((folder / "meta.json").read_text(encoding="utf-8-sig"))["size"]
            frame = image.copy(0, 0, size["x"], size["y"])  # first frame only
            if result is None:
                result = frame
            else:
                painter = QtGui.QPainter(result)
                painter.drawPixmap(result.rect(), frame)
                painter.end()
        return None if result is None else trim(result)


def trim(pixmap):
    """center visible pixels in a square since most sprites are mostly empty or lopsided"""
    image = pixmap.toImage()
    visible = [(x, y) for y in range(image.height()) for x in range(image.width())
               if image.pixelColor(x, y).alpha()]
    if not visible:
        return None
    xs, ys = zip(*visible)
    width, height = max(xs) - min(xs) + 1, max(ys) - min(ys) + 1
    art = pixmap.copy(min(xs), min(ys), width, height)

    side = max(width, height)
    canvas = QtGui.QPixmap(side * 2, side * 2)
    canvas.fill(QtCore.Qt.GlobalColor.transparent)
    painter = QtGui.QPainter(canvas)
    painter.drawPixmap(QtCore.QRect(side - width, side - height, width * 2, height * 2), art)
    painter.end()
    return canvas


class IconLayer(pg.GraphicsObject):
    """draws pixmaps at map positions"""

    def __init__(self):
        super().__init__()
        self.points, self.size = [], 16
        self.setZValue(10)

    def set_points(self, points):
        self.points = points
        self.update()

    def boundingRect(self):
        return self.viewRect() or QtCore.QRectF()

    def viewRangeChanged(self):
        self.prepareGeometryChange()

    def paint(self, painter, *args):
        to_screen = painter.transform()
        painter.save()
        painter.resetTransform()  # otherwise icons would scale and flip with the map
        half = self.size / 2
        for x, y, pixmap in self.points:
            center = to_screen.map(QtCore.QPointF(x, y))
            target = QtCore.QRectF(center.x() - half, center.y() - half, self.size, self.size)
            painter.drawPixmap(target, pixmap, QtCore.QRectF(pixmap.rect()))
        painter.restore()
