# Data Documentation – Trento (final version)

The project data consists of 8 GeoPackage files with 15 layers on the municipality of Trento: road network, noise, pedestrian accessibility, lighting, trees, house numbers, incidents and the municipal boundary. All of them are in EPSG:25832 and contained within the municipal boundary.

## 1. Overview

| File | Layer | Geometry | Features |
| --- | --- | --- | --- |
| streets.gpkg | street\_graph | Lines | 5,876 |
| acustic.gpkg | acoustic\_graph | Lines | 5,876 |
| boundaries.gpkg | trento\_municipality | Multipolygon | 1 |
| civic.gpkg | house\_numbers | Points | 26,380 |
| incidents.gpkg | incidents | Points | 16,685 |
| illumination.gpkg | lamps | Points | 5,295 |
| tree.gpkg | tree | Points | 13,456 |
| tree.gpkg | tree-row | Lines | 17 |
| accessibility.gpkg | crossings\_points | Points | 2,303 |
| accessibility.gpkg | kerbs\_and\_barriers\_points | Points | 4,605 |
| accessibility.gpkg | tactile\_and\_audio\_aids | Points | 2,658 |
| accessibility.gpkg | elevators\_points | Points | 24 |
| accessibility.gpkg | steps | Lines | 640 |
| accessibility.gpkg | ramps\_lines | Lines | 7 |
| accessibility.gpkg | surfaces\_and\_inclines | Lines | 6,196 |

The `fid` (primary key) and `geom` (geometry) columns are present in every layer and are not repeated in the tables. "Populated" means the number of features with a non-null value.

## 2. Data dictionary

### 2.1 street\_graph (streets.gpkg)

Street graph of the municipality: 5,876 arcs, 775.5 km in total, average length 132 m.

| Field | Populated | Description (to be verified) |
| --- | --- | --- |
| ogc\_fid | 5,876 | Original identifier of the arc (1–7,730) |
| codice | 5,876 | Street code (1,146 values; 172 arcs with 0) |
| strada | 5,876 | Street code, identical to `codice` by structure |
| desvia | 5,704 | Street name, e.g. "VIA A. DEGASPERI" (172 null) |
| fumetto | 5,704 | Label shown on the map, equal to `desvia` |
| vifraz | 5,876 | Hamlet: always "TRENTO" |
| sensouni | 5,876 | One-way flag: 0 = no (4,595), 1 = yes (1,281) |
| tipo\_arco | 731 | Arc type: PRINCIPALE (main, 636) or SECONDARIO (secondary, 95) |
| tipo\_cod | 5,874 | Arc type code: 0 (5,301), 1 (537), 2 (36) |
| tipo\_stra | 522 | Administrative classification (21 values, e.g. "SS 12 svincoli", "Autostrada A22", "SP 85 del Monte Bondone") |

### 2.2 acoustic\_graph (acustic.gpkg)

Same geometry as street\_graph (the 5,876 geometries and the `ogc_fid` values match), with additional acoustic attributes. It contains all the fields of 2.1 plus:

| Field | Populated | Description (to be verified) |
| --- | --- | --- |
| tratto\_id | 5,876 | Progressive identifier of the segment (0–5,875, unique) |
| classe\_acustica | 5,869 | Municipal acoustic class from 1 to 6: 3 (2,832), 2 (1,930), 4 (672), 1 (243), 5 (130), 6 (62); 7 null |
| classe\_acustica\_max | 5,869 | Maximum acoustic class of the segment, scale 1–6 |
| quota\_pertinenza\_strade\_70\_60 | 5,876 | Share (0–1) of the segment within the road buffer zone with 70/60 dB limits |
| quota\_pertinenza\_strade\_65\_55 | 5,876 | As above, 65/55 dB limits |
| quota\_pertinenza\_ferrovia\_70\_60 | 5,876 | Share (0–1) within the railway buffer zone, 70/60 dB limits |
| quota\_pertinenza\_ferrovia\_65\_55 | 5,876 | As above, 65/55 dB limits |

### 2.3 trento\_municipality (boundaries.gpkg)

A single feature: the boundary of the municipality of Trento (Multipolygon, 157.84 km², perimeter 76,507 m).

| Field | Value | Description (to be verified) |
| --- | --- | --- |
| COD\_RIP | 2 | Geographic macro-area code |
| COD\_REG | 4 | Region code |
| COD\_PROV | 22 | Province code |
| COD\_CM | 0 | Metropolitan city code |
| COD\_UTS | 22 | Supra-municipal territorial unit code |
| PRO\_COM | 22205 | Municipality code |
| PRO\_COM\_T | 022205 | Municipality code with leading zero |
| COMUNE | Trento | Municipality name |
| CC\_UTS | 1 | Provincial capital flag |
| Shape\_Leng | 76,507.13 | Perimeter in meters |
| Shape\_Area | 157,839,847 | Area in square meters |

### 2.4 house\_numbers (civic.gpkg)

26,380 house numbers (points), all inside the municipal boundary.

| Field | Populated | Description (to be verified) |
| --- | --- | --- |
| ogc\_fid | 26,380 | Original identifier (1–40,283) |
| civico\_num | 26,380 | House number (1–340) |
| civico\_let | 3,214 | Letter or "barrato" suffix of the house number (61 values, also includes digits) |
| civico\_alf | 26,380 | Full house number as text (1,347 values) |
| desvia | 26,380 | Street name (998 values) |
| strada | 26,380 | Street code |
| cap | 26,380 | Postal code: 38123 (9,307), 38121 (9,053), 38122 (8,020) |
| tipo\_num | 26,380 | Always "principale" (main) |
| tipo\_en | 26,380 | Always "front entrance" (translation of `tipo_num`) |
| ingresso | 26,380 | Entrance type: abitazione (home) 10,310, cancello (gate) 8,927, altro (other) 7,143 |
| ingr\_en | 26,380 | English translation of `ingresso` |
| fumetto | 26,380 | Label "STREET, number", unique |
| url | 26,380 | Query fragment (codiceVia, numeroCivico, barraCivico), not a complete URL |
| sobborgo | 26,380 | Hamlet (16 values: Trento 12,028, Gardolo 2,628, Cognola 2,375, Mattarello 1,487, Meano 1,339, Povo 1,320, Villazzano 1,245, Sopramonte 1,179, Ravina 699, Sardagna 507, Cadine 437, Romagnano 391, Villamontagna 282, Montevaccino 165, Baselga del Bondone 152, Vigolo Baselga 146) |

Street names (`desvia`) are the official ones, all caps and often abbreviated: 236 names contain abbreviations, such as initials of first names ("PIAZZA C. BATTISTI"), street types ("P.ZZA", "P.TTA", "VIC.", "STR.", "P.GGIO") and other words ("F.LLI", "DIR."). "S." stands both for "San"/"Santa" ("PIAZZA S. MARIA MAGGIORE") and for an initial ("PIAZZA S. PELLICO"). Accents are written as apostrophes ("LOCALITA'"), and some names contain numbers ("VIA 4 NOVEMBRE", "P.TTA DUE SETTEMBRE 1943"). No full-name street directory is available. Used by the address search (`etl/build-geocoding.sh`).

### 2.5 incidents (incidents.gpkg)

16,685 incidents (points) between 2002 and 2020, all inside the boundary.

| Field | Populated | Description (to be verified) |
| --- | --- | --- |
| id | 9,989 | Identifier, decimal type (28–10,196); 6,696 null |
| numero | 16,685 | Progressive number of the incident within the year (1–1,378) |
| anno | 16,685 | Year (2002–2020) |
| coordx, coordy | 16,685 | Coordinates in meters (EPSG:25832), consistent with the geometry |
| fumetto | 16,685 | Label, e.g. "anno 2017 n. 524" |
| x\_gps, y\_gps | 16,685 | Longitude and latitude in degrees (WGS84), 11.03–11.18 and 45.98–46.15 |

### 2.6 lamps (illumination.gpkg)

5,295 street lamps (points), 33.5 per km², all inside the boundary. The layer has only four fields and does not describe the characteristics of the lamps, only their position.

| Field | Populated | Description |
| --- | --- | --- |
| full\_id | 5,295 | OSM identifier, "n" + `osm_id` (unique) |
| osm\_id | 5,295 | OSM node identifier (unique) |
| osm\_type | 5,295 | Always "node" |
| highway | 5,295 | Always "street\_lamp" |

### 2.7 tree and tree-row (tree.gpkg)

`tree`: 13,456 trees (points), 85.3 per km², all inside the boundary. `tree-row`: 17 tree rows (lines, 1.5 km in total).

| Field | Populated | Description |
| --- | --- | --- |
| full\_id, osm\_id, osm\_type | 13,456 | OSM identifiers (unique); `osm_type` always "node" |
| natural | 13,456 | Always "tree" |
| denotation | 1,479 | avenue 834, urban 588, natural\_monument 52, agricultural 2, landmark 1, garden 1, street 1 |
| height | 53 | Height in meters as text, mixed formats (e.g. "34" and "28 m") |
| circumference | 43 | Circumference as text, mixed formats (e.g. "6.42" in meters and "570 cm") |
| ref:masaf | 44 | Code of the register of monumental trees (e.g. "002/L378/TN/22") |
| ele | 44 | Elevation in meters above sea level, as text |

`tree-row` has `full_id`, `osm_id`, `osm_type` (always "way"), `natural` (always "tree\_row") and `leaf_type` (9 populated, all "broadleaved").

### 2.8 accessibility.gpkg

Seven layers on pedestrian accessibility, with OpenStreetMap tags, clipped to the municipal boundary.

**crossings\_points** (2,303 points): `osm_id` unique; `highway` always "crossing"; `crossing` (1,760 populated): marked 446, zebra 432, uncontrolled 423, unmarked 306, traffic\_signals 152, yes 1; `kerb` (70): lowered 37, flush 23, no 5, raised 5; `tactile_paving` (1,394): no 1,211, yes 176, incorrect 7.

**kerbs\_and\_barriers\_points** (4,605 points): `barrier` (4,402): gate 2,811, kerb 783, lift\_gate 433, bollard 171, cycle\_barrier 105, block 79, others 20; `kerb` (853): lowered 395, flush 259, no 123, raised 76; `tactile_paving` (933): no 851, yes 82; `wheelchair` (67): yes 41, no 23, limited 3.

**tactile\_and\_audio\_aids** (2,658 points): `tactile_paving` (2,654): no 2,361, yes 286, incorrect 7; `traffic_signals_sound` (138): no 113, yes 25; `traffic_signals_vibration` (120): no 107, yes 13.

**elevators\_points** (24 points): `highway` always "elevator"; `wheelchair` populated in 8, always "yes".

**steps** (640 lines, 7.6 km): `incline` (357): down 182, up 175; `step_count` (226, text, 50 values); `handrail` (345): yes 227, no 118; `ramp` (286): no 267, yes 15, separate 4.

**ramps\_lines** (7 lines, 0.1 km): `highway` footway 6, cycleway 1; `ramp` (6): no 5, separate 1; `ramp_wheelchair` (2): yes 1, no 1; `incline` (5): up 3, down 2; `wheelchair` is a column that is always empty.

**surfaces\_and\_inclines** (6,196 lines, 420.6 km): `highway` (6,071): footway 5,121, path 549, pedestrian 354, cycleway 31, others 16; `surface` (6,016, 35 values): asphalt 3,379, sett 739, paving\_stones 707, ground 257, concrete 244, paved 154, gravel 76, grass 69; `smoothness` (637): good 333, excellent 162, intermediate 113, bad 16, very\_bad 8, very\_horrible 3, impassable 2; `incline` (115, text): up 49, down 45, 10% 11, 5% 4, 15% 3, 20% 2, "20" 1; `width` (114, text, in meters, 17 values); `wheelchair` (149): yes 103, no 37, limited 9; `name` (470).

## 3. Coordinate reference system and geographic coverage

| Aspect | Value |
| --- | --- |
| CRS of all files | EPSG:25832, ETRS89 / UTM zone 32N, units in meters |
| Extent of the municipal boundary | X 656,332–669,689, Y 5,093,590–5,113,227 |
| Municipality area | 157.84 km² |

## 4. Known limitations

1. **Lighting as position only.** `lamps` contains the position of the street lamps but not the lamp type, the power or the status (on or off): it allows counting the lamps along a route, not measuring light. OpenStreetMap may not include all real lamps, so the absence of points does not mean a dark street. 1 duplicate geometry remains.
2. **Incomplete accessibility attributes.** `smoothness` is present for 10% of the segments of `surfaces_and_inclines`, `wheelchair` for 2.4%, `incline` for 1.9% and `width` for 1.8%. In `tactile_paving`, "no" often means the data is not mapped, not that tactile paving is missing.
3. **Numeric fields stored as text.** `step_count`, `width`, `incline` and, in the trees layer, `height`, `circumference` and `ele` are text fields; `incline` mixes "up"/"down" and percentages ("10%", "20").
4. **Lines split by clipping.** In `surfaces_and_inclines`, 17 `osm_id` values are repeated because clipping split some lines into several parts.
5. **Street graph.** 172 of the 5,876 arcs have no name (`codice` = 0, `desvia` null) and `ogc_fid` has gaps (maximum 7,730 with 5,876 rows).
6. **Incidents.** `id` is null in 6,696 rows (and stored as decimal); `fumetto` has inconsistent spacing ("anno 2003  n.37" and "anno 2017 n. 524"); 2002 and 2020 appear to be partial years (455 and 588 incidents versus 750–1,230 in the other years): to be verified with the source.
7. **OSM data and time.** OSM data reflects the state at the time of extraction, and incidents stop in 2020.
