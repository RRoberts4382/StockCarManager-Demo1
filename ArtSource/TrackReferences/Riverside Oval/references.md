# Riverside Oval references

Riverside Oval is the fictional half-mile asphalt layout stored as track ID 1. Its original model uses 20-degree turns, 5-degree straights, and a nominal 9 m width.

## Estimated qualifying reference

Use New Smyrna Speedway as a comparison because it is also a banked half-mile asphalt oval. NASCAR lists 23-degree turns there, and the published track is wider than the fictional Riverside layout. The comparison gives Riverside a reference pace of 17.734 seconds at 101.499944 mph. The time comes from Tristan McKee's second qualifying lap in the 2026 ASA STARS National Tour event. Riverside's reference is a game estimate. [NASCAR track profile](https://www.nascar.com/news-media/2022/02/07/new-smyrna-speedway-track-profile/) · [ASA official qualifying sheet](https://assets.starsnationaltour.com/results/2026/stars/26STARS_newSmyrnaResultsQualifying.pdf)

## Modeled Riverside driving-geometry candidate

- The original catalog definition is the reference for this fictional oval. ID 1 now displays as Riverside Procedural and retains its original geometry and event data. Modeled Riverside Oval uses ID 37.
- The modeled candidate keeps a half-mile asphalt lap, 9 m racing width, 3.6576 m apron, 5-degree straight banking, 20-degree turn banking, 20 stalls, and a 45 mph pit limit. The nominal straight length is 134.575 m. Curve easements and continuous banking blends replace the older joins. The straight pit lane is retained and both approaches are fitted to the new apron.
- The generator, Blender source, and offline replay script are in `ArtSource/RiversideOval`. Run the generator with Blender 5.3 using `Tracks/1.json` as the input. It writes the candidate definition as `37.json` and the exported mesh as `RiversideOval.fbx`. The Unity resource basename `RiversideOvalModel` avoids a collision with the bundled legacy JSON.
- The preferred line check sampled the full lap at 1,600 stations with two curvature windows. Nominal tire clearance on the 1.8 m footprint is 6 cm at the inside apex and 18 cm at the outside straight edge.
- Offline replay passed 13,347 probes and 54,892 pavement and paint winding checks in the editable source and reimported FBX. The final Unity layout preflight passed 13,549 probes across Unity, Blender, and FBX. All nine registered Unity checks passed across IDs 1 and 37, including Test Practice, generated schedules, a driven practice pit stop for each layout, and a modeled two-car recovery with a caution hold and green restart. Day and night In-Car, Spotter, and mirror captures were reviewed. The Windows player copied both catalog entries exactly and loaded modeled Track View.
