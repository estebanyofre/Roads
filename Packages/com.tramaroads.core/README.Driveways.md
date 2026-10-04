# Driveway openings

`RoadSection.driveways` defines zero or more driveway openings for one road section. The list is empty by default, so existing sections keep their current geometry until an opening is added. Configure the list on the `RoadSection` in the Inspector, then rebuild the section to apply it.

Each `RoadDrivewayFeature` has six independent settings:

| Setting | Meaning |
| --- | --- |
| Enabled | Whether this entry changes generated geometry. Disabled entries do not cut sidewalks or curbs and do not participate in overlap checks. |
| Side | Left or right when looking in the direction of increasing station, from section start to section end. |
| Station | Centre of the clear opening, in metres along the section centreline. |
| Width | Clear opening width along the road. Minimum 0.5 m. |
| Transition length | Longitudinal ramp length extending from each end of the clear opening. Minimum 0.1 m. |
| Height | Rise at the outer edge of the driveway apron, measured from the local road surface. Range 0–0.12 m; the default 0.12 m matches the existing sidewalk level. |

The ramp spans the full sidewalk width. At the road edge it meets the road surface; at the outer edge it reaches the configured height. Its ends meet the ordinary sidewalk at the ordinary 0.12 m height. The curb is absent over the full ramp interval, which includes the clear width and both transitions, and each remaining curb segment has a closed end.

For example, a 30 m section can have separate driveways on both sides and two independent openings on the right:

```csharp
road.driveways = new List<RoadDrivewayFeature>
{
    new RoadDrivewayFeature
    {
        side = RoadSectionSide.Left,
        station = 8f,
        width = 3f,
        transitionLength = 1f,
        height = 0.08f
    },
    new RoadDrivewayFeature
    {
        side = RoadSectionSide.Right,
        station = 10f,
        width = 3.5f,
        transitionLength = 1.2f,
        height = 0.10f
    },
    new RoadDrivewayFeature
    {
        side = RoadSectionSide.Right,
        station = 21f,
        width = 4f,
        transitionLength = 1.2f,
        height = 0.12f
    }
};
```

Rebuild validation rejects non-finite values, unsupported ranges, openings outside the section, an opening on a side without a sidewalk, and any positive overlap between openings or transitions on the same side. Entries on opposite sides can share stations. A rejected rebuild leaves the last generated geometry and its colliders in place. The same road-path sampler drives straight and curved alignments, vertical profiles, and inclined reference planes. Sidewalk material references and generated sidewalk colliders are retained for ramp meshes.

These meshes provide a geometric driveway apron only. They do not certify accessible design or satisfy any local standard: required clear widths, slopes, landings, tactile warnings, drainage, and vehicle access remain to be designed against applicable rules. Driveways do not create or change traffic lanes and do not trigger terrain reconstruction.
