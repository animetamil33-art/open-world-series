# Water: baseline and plan (before any water change)

Baseline captured at b141, seed 7, generator 10, probe flags noted per line. This is the reference the
water work is checked against; nothing in it may drift in phases 1 and 2.

## Baseline numbers (probe: --owswater --owsshot)
- PASS water=True wetCells=740 depthBounded=True connected=True meshes=True
- patch: cells=1681 wet=740 dry=941 shoreBand=41 isolatedWet=0 maxDepth=0.48 levelRange=5.03 bed=7.00 levelAtCentre=7.74
- mask: min=0.000 max=0.850 mean=0.398 samples=441
- meshes: waterNodes=9, visibleWaterMeshes=21 of 21, tiles visible 81 of 81
- ocean plane node y=-0.60, found=1
- spawn dry, level=-26.80, nearest water at logical (-1440,480), 1518 m away

## Baseline ford (probe: --owsford --owsshot)
9 PASS, 1 FAIL:
- FAIL entrance edge and existing trail vertices meet at the same position
That failure is the seam defect phase 1 fixes. Every other ford check passes: identical crossings for the same
seed, deterministic markers, markers dry and clear, crossing loadable before the village ring, live deck height,
shared interior edges, closed ribbon outlines, trail faces up with no folded joins, entrances dry and clear,
two decorative meshes with no collision.

## Frames on file
b78-water-aerial.png (river and terrain from above), b78-water-shore.png (coast), b78-water-off.png and
b78-water-noocean.png (comparison builds).

## Still to capture before phase 1 starts
- inland basin (probe: --owspond) and its numbers
- a chunk crossing frame: the same crossing seen from the tile boundary it spans
- a ford frame at the crossing named in the log: village -8,0 at (-3301.8, 576.8), len 36.1, dir (0.656, 0.755)

## Phase 1: surface-only seam fix (save-safe)
Changes: the ford entrance/trail vertex seam that fails above, and any tile-boundary gap in WaterSurface where
a quad is dropped because one corner is dry.
Stays byte-identical: WorldSeedManager seed, Gen10Terrain.Height, WetD, DryBelow 0.20, BankDrop 2.60,
BedDepth 1.60, the 40 m lattice, channel contour and width, course bend, Gen13Mouth, village placement, water
levels, ocean plane height. Old saves therefore keep identical terrain, identical river courses, identical
village sites and identical water levels; only the surface drawn on top changes.

## Phase 2: water look (save-safe)
Shader depth ramp, fresnel, white band, sine wash, ocean extent. No height function change.

## Phase 3: deferred, needs explicit approval
Anything that carves differently: channel width or contour, bend, basin or mouth counts, lattice spacing.
That moves terrain under saved builds and moves village sites, so it would ship as a new generator version
(Gen14) with old saves pinned to Gen13. Not started, not planned in detail, and not part of b142.

## Baseline: inland basins (probe: --owspond), captured 5:01 PM
The pond probe runs its own worlds, not the seed-7 one, and it runs generator 12. Numbers as printed:
- seed 424242: 5 ponds within 3 km, nearest 952 m, pond at (311,-3702) r=20, centre depth 1.9, ring min 5.7, all centres wet, dry ring all round.
- seed 7777: 7 ponds within 3 km, nearest 1298 m, all centres wet, dry ring all round.
- seed 33333: 4 ponds within 3 km, nearest 528 m; pond (-2997,834) r=27 centre -3.5 ring min 4.5, pond (-2042,954) r=20 centre -23.4 ring min 4.0, pond (-2884,1533) r=17 centre 3.1 ring min 6.4.
Finding that matters for the plan: the seed-7 generator-10 baseline world has no inland ponds at all, because ponds only exist from generator 12. So the inland-basin baseline has to be captured on a gen-12 or gen-13 world and kept as a second baseline, not folded into the seed-7 one.

## The failing ford seam, measured (probe: --owsford, printed at the end of the run)
OWSENTRANCE SEAM n=7 start=(-6.306885, -7.104431) axis=(0.6417, 0.7670)
closest=0.0000, 0.0000, 0.0000, 0.0000, 0.0002, 0.0001, 0.0000
Reading: the entrance mesh puts SEVEN vertices on the join edge where the trail has THREE, and those vertices sit
on the trail's vertices to within 0.2 mm. So the seam check does not fail on position, it fails on topology
(`join.Length == 3`): a T-junction with four extra vertices along the shared edge. Positions agreeing to 0.2 mm is
why it looks fine in a still and can still crack when the two edges interpolate differently.
Phase 1 therefore has two possible readings and they are not the same work:
- (a) topology fix: make the entrance mesh's join edge use exactly the trail's three vertices, which changes the
  entrance mesh only and leaves the terrain and the water surface untouched;
- (b) assertion fix: relax the probe to accept extra vertices that lie on the edge. That would make the check
  pass without changing the mesh, so it must not be counted as fixing the seam.
Plan: (a). (b) only if (a) proves to move the water surface.

## Where the topology fix goes (found, not yet done)
The entrance is built in StructureField.Entrances.cs: a connector from FindEntrance() is turned into a ribbon by
TrailRibbon(st, centre, connector, 0, connector.Count-1, ...) and its first row is the join edge. The probe's
join filter collects 7 vertices there where the trail end has 3, so the fix is to make the entrance's first row
emit the trail end's own three vertices (same count, same positions, same order) instead of a denser cross-section.
Then the probe's `join.Length == 3` and the 0.001 m2 position test both hold, and no other water or terrain value
changes.

## Phase 1, attempt 1 (reverted) and what it proved
Tried: rebuild the entrance's first segment as a plain 3-column strip (TrailRibbon cols is 7 when worn, 3 when
not) and start the worn 7-column ribbon at the next row.
Probe result: join edge count went 7 -> 3 (the count the check wants) but the three vertices landed 0.1253,
0.0877 and 0.1455 m from the road's own end vertices, where before they were 0.0000 m. A coincident T-junction
became a real 9-15 cm gap, so it was reverted.
Conclusion: the entrance's join row must be built FROM the road ribbon's own end row (three positions and their
colours), handed over between the two builders, not regenerated from width/phase/tangent maths on the entrance
side. Road ribbons are built at StructureField.Tracks.cs:93; the entrance at StructureField.Entrances.cs:102.
Next step: have TrailRibbon return its final row (positions + colours) for road runs, keep it keyed by the road,
and have the entrance emit that row as its own first row before the 7-column ribbon starts.

## Engine facts: what the foam surface will and will not draw under GL Compatibility (b150, measured)
Two dead ends cost an hour each, so they are recorded here before anyone tries them again. Both were measured on
the foam surface only (surface 1 of 2 on the water mesh), in the same probe run and the same frame, with the water
surface beside it drawing normally.

1. Alpha transparency on the foam surface renders nothing. With `Transparency = Alpha` on the foam's
   StandardMaterial3D the band disappeared completely and the log printed no error; with
   `Transparency = Disabled` the same geometry drew (15,124 magenta pixels). The fade therefore rides in the
   vertex colour as a blend into the water shader's shallow colour, never in alpha.
2. A richer custom shader on the foam surface renders nothing, silently. A minimal `shader_type spatial` with
   `ALBEDO = vec3(1)` drew 14,737 pixels. Adding uniforms, a varying, per-vertex work or `MODELVIEW_MATRIX`
   drew zero pixels with no shader compile error in the log. The band is drawn with a stock
   StandardMaterial3D (unshaded, vertex colour as albedo) for that reason, and `OWSFOAMMAT` prints the material's
   real shading/transparency/cull state every build so the material in use is never assumed.

Reading the two together: on this project's Compatibility renderer the reliable path for the foam is plain
geometry, an opaque stock material, and colour carried in the vertex data.

## Engine facts: the tonemap exposure grades every white down to grey (b150, measured)
Main.cs builds the world environment with `TonemapMode = Linear` and `TonemapExposure = 0.48`, and line 379
re-sets the exposure every frame from `_skyExp = {0.40, 0.40, 0.46, 0.48, 0.48, 0.44, 0.40, 0.40}` by time of
day. Under a Linear tonemapper the exposure is a straight multiply before the sRGB encode, so an unshaded pure
white surface renders 184, not 255. Measured, not inferred: a debug material of pure magenta (1,0,1) drawn on the
foam surface at the river camera came back (184,0,184) with fog disabled, and (183,13,184) with the scene fog on,
so the fog adds about 14 to the black channel on top of the exposure.

That single number is why every white foam attempt read as a concrete kerb: the geometry and the material were
correct and the frame was dimming them. A white that must land above 225 in every channel needs its colour scaled
by at least 1/0.40 = 2.5, and the matching inner vertex colour must be divided by the same factor so the band's
inner edge still renders exactly the water shader's shallow colour. The foam material now carries that scale
(`Scale` in WaterSurface.cs) and `OWSFOAMMAT` prints the albedo it used.

Consequence for the width: at a 2.5 albedo every vertex colour above about 0.85 saturates to 255, so the white
core is much wider on screen than the vertex ramp suggests. Width has to be judged on the frame (median vertical
white run, longest run), not on the geometry.

## Known gap: the pond camera measures a 1 px foam median (b150, accepted)
The four-camera check runs at river, shore-grazing, lake and pond. At b150 the river measures a median vertical
near-white run of 3 px with a longest of 7, the grazing and lake cameras 2, and the pond 1 with a longest of 4.
The pond is the only one outside the 2 to 4 px target, and the reason is not the foam: the pond's shore sits
inside the near floor of the distance gate (dk = clamp(pow(dist/12, 2.4), 0.28, 4.0)), so its band is as narrow as
the gate allows. Raising the floor far enough to put the pond at 2 px would take the river foreground from a
longest run of 7 to about 14, which is the white road that was rejected twice.

The real fix is a width per water body - rivers are seen along their length and want a thin line, ponds are small
and seen across and want a wider one - and that needs the band builder to know which body it is drawing, which it
does not today. Tried and reverted: sampling Gen10Terrain.PondCover at the segment midpoint and widening by 1.9.
It changed the pond frame by nothing at all (580 near-white pixels, median 1, before and after), so either the
cover field is zero along the pond's waterline or that frame's shore is not inside it. Do not rediscover this as
a mystery: the number is 1, the cause is the gate floor, and the fix is the plumbing above.

Metric: tools/foam-width.py, near-white meaning every channel above 225, vertical runs over every column, HUD
boxes excluded (the compass, the clock panel and the aiming crosshair otherwise put the same 38 px and 9 px runs
in every frame).
