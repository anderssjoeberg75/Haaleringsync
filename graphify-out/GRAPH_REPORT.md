# Graph Report - Haale2 sync  (2026-12-09)

## Corpus Check
- cluster-only mode — file stats not available

## Summary
- 232 nodes · 435 edges · 10 communities (8 shown, 2 thin omitted)
- Extraction: 98% EXTRACTED · 2% INFERRED · 0% AMBIGUOUS · INFERRED: 7 edges (avg confidence: 0.85)
- Token cost: 0 input · 0 output

## Graph Freshness
- Built from commit: `33b251c7`
- Run `git rev-parse HEAD` and compare to check if the graph is stale.
- Run `graphify update .` after code changes (no API cost).

## Community Hubs (Navigation)
- Community 0
- Community 1
- Community 2
- Community 3
- Community 4
- Community 5
- Community 6
- Community 7
- Community 8

## God Nodes (most connected - your core abstractions)
1. `Program` - 35 edges
2. `MainForm` - 32 edges
3. `SyncDatabase` - 23 edges
4. `BleSession` - 17 edges
5. `RoundedButton` - 15 edges
6. `SleepNight` - 15 edges
7. `RingSettingsData` - 15 edges
8. `MetricSample` - 12 edges
9. `RoundedCardPanel` - 12 edges
10. `DeviceInfoData` - 11 edges

## Surprising Connections (you probably didn't know these)
- `MainForm` --references--> `RoburFormaClient`  [EXTRACTED]
  src/HaaleSyncGui.cs → src/RoburFormaClient.cs

## Import Cycles
- None detected.

## Communities (10 total, 2 thin omitted)

### Community 0 - "Community 0"
Cohesion: 0.09
Nodes (9): MetricSample, Date, RawValue, Time, Timestamp, Value, Program, BleSession (+1 more)

### Community 1 - "Community 1"
Cohesion: 0.10
Nodes (8): MainForm, CredentialStore, RoburFormaClient, RoburFormaCredentials, BaseUrl, Email, Password, RememberMe

### Community 2 - "Community 2"
Cohesion: 0.09
Nodes (15): DarkTextBoxWrapper, InnerBox, RoundedButton, BorderColor, CornerRadius, DisabledColor, HoverColor, NormalColor (+7 more)

### Community 3 - "Community 3"
Cohesion: 0.09
Nodes (6): HaaleSync.Gui, HaaleSync, RoburFormaSyncResult, IsPlaceholder, Message, Success

### Community 4 - "Community 4"
Cohesion: 0.08
Nodes (24): BatteryData, Charging, MeasuredAt, Percent, DeviceInfoData, CapabilitiesVersion, FirmwareRevision, HardwareRevision (+16 more)

### Community 5 - "Community 5"
Cohesion: 0.14
Nodes (14): SleepNight, AwakeMinutes, Date, DaysAgo, DeepMinutes, LightMinutes, RawHex, RemMinutes (+6 more)

### Community 6 - "Community 6"
Cohesion: 0.17
Nodes (12): RingSettingsData, HeartRateEnabled, HeartRateIntervalMin, HrvEnabled, RawHrSettings, RawHrvSettings, RawPreferences, RawSpO2Settings (+4 more)

### Community 7 - "Community 7"
Cohesion: 0.25
Nodes (8): StepInterval, Calories, Date, DistanceMeters, Steps, Time, TimeIndex, Timestamp

## Knowledge Gaps
- **73 isolated node(s):** `Date`, `RawValue`, `Time`, `Timestamp`, `Value` (+68 more)
  These have ≤1 connection - possible missing edges. (Counts symbols only; 107 node(s) total have ≤1 connection when file, concept and rationale nodes are included.)
- **2 thin communities (<3 nodes) omitted from report** — run `graphify query` to explore isolated nodes.

## Suggested Questions
_Questions this graph is uniquely positioned to answer:_

- **Why does `Program` connect `Community 0` to `Community 3`, `Community 4`?**
  _High betweenness centrality (0.245) - this node is a cross-community bridge._
- **What connects `Date`, `RawValue`, `Time` to the rest of the system?**
  _73 weakly-connected nodes found - possible missing edges._
- **Should `Community 0` be split into smaller, more focused modules?**
  _Cohesion score 0.08874912648497554 - nodes in this community are weakly interconnected._
- **Why does `MainForm` connect `Community 1` to `Community 8`, `Community 2`, `Community 3`?**
  _High betweenness centrality (0.228) - this node is a cross-community bridge._
- **Should `Community 1` be split into smaller, more focused modules?**
  _Cohesion score 0.09615384615384616 - nodes in this community are weakly interconnected._
- **Why does `SyncDatabase` connect `Community 4` to `Community 0`, `Community 3`, `Community 5`, `Community 6`, `Community 7`?**
  _High betweenness centrality (0.131) - this node is a cross-community bridge._
- **Should `Community 2` be split into smaller, more focused modules?**
  _Cohesion score 0.08636977058029689 - nodes in this community are weakly interconnected._