import { Entity } from "./game.js";
import * as sidePanel from "./sidePanel.js";

export const entityClassName = "entity";        // on every entity's dot, so a click can tell it hit one

// in metres on the ground, so a dot grows and shrinks with the provinces as the map zooms
const radiusInMetres = 10_000;

// half of all neighbouring provinces have their centres less than 2 degrees apart, so about a second's move
const speedInDegreesPerSecond = 2;

// the dark border keeps a dot visible on its owner's own provinces, which share its colour
const baseStyle: L.CircleMarkerOptions = { radius: radiusInMetres, fillOpacity: 1, color: "#000", weight: 1, className: entityClassName };

// one entity on the map: it knows where it is and where it is going, and moves a little every frame
export class EntityDot {
  private position: L.LatLng;
  private target: L.LatLng;
  private readonly circle: L.Circle;

  constructor(map: L.Map, entity: Entity, position: L.LatLng) {
    this.position = position;
    this.target = position;
    this.circle = L.circle(position, { ...baseStyle, fillColor: entity.owner.colour });
    this.circle.on("click", () => sidePanel.selectEntity(entity.id));
    this.circle.addTo(map);
  }

  setTarget(target: L.LatLng): void {
    this.target = target;
  }

  moveTowardTarget(secondsPassed: number): void {
    const hasArrived: boolean = this.position.equals(this.target);
    if (hasArrived) return;

    this.position = this.findNextPosition(secondsPassed);
    this.circle.setLatLng(this.position);
  }

  remove(): void {
    this.circle.remove();
  }

  private findNextPosition(secondsPassed: number): L.LatLng {
    const latitudeLeft: number = this.target.lat - this.position.lat;
    const longitudeLeft: number = this.target.lng - this.position.lng;
    const distanceLeft: number = Math.hypot(latitudeLeft, longitudeLeft);
    const stepLength: number = speedInDegreesPerSecond * secondsPassed;
    // a full step would jump past the target, and the dot would shake back and forth around it
    const isLastStep = stepLength >= distanceLeft;
    if (isLastStep) return this.target;

    const latitudeDirection: number = latitudeLeft / distanceLeft;
    const longitudeDirection: number = longitudeLeft / distanceLeft;
    const nextLatitude: number = this.position.lat + latitudeDirection * stepLength;
    const nextLongitude: number = this.position.lng + longitudeDirection * stepLength;
    return L.latLng(nextLatitude, nextLongitude);
  }
}
