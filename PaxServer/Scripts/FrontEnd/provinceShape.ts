import * as debugPanel from "./debugPanel.js";
import { Province } from "./game.js";
import * as sidePanel from "./sidePanel.js";

// one entry of provinces.geojson
export type Outline = GeoJSON.Feature<GeoJSON.Polygon | GeoJSON.MultiPolygon, { readonly id: string }>;

export const provinceClassName = "province";    // on every province's <path>, so a click can tell it hit one

// grey until it is first recoloured
const startingStyle: L.PathOptions = { fillOpacity: 1, fillColor: "#9a9a9a", color: "#333", weight: 1, className: provinceClassName };

// one province on the map. its outline and its id never change, so its click never does either
export class ProvinceShape {
  readonly centre: L.LatLng;                    // of its bounding box, so it can fall outside a crescent-shaped province
  private readonly shape: L.GeoJSON;

  constructor(map: L.Map, outline: Outline) {
    const id: string = outline.properties.id;
    this.shape = L.geoJSON(outline, { style: startingStyle });
    this.shape.on("click", () => selectProvince(id));
    this.shape.addTo(map);
    this.centre = this.shape.getBounds().getCenter();
  }

  recolour(province: Province): void {
    this.shape.setStyle({ fillColor: province.owner.colour });
  }
}

function selectProvince(provinceId: string): void {
  sidePanel.selectProvince(provinceId);
  debugPanel.selectProvince(provinceId);
}
