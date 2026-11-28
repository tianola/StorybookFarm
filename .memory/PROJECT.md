# Storybook Farm — Project

- Unity 6000.6.7f1 URP client: `Client/Assets/Scripts`; runtime-generated UGUI; procedural Storybook world.
- ASP.NET Core 8 authoritative loopback server: `Server/`; Unity-safe DTOs and shared world bounds in `Shared/Runtime/Contracts.cs`.
- World persistence: JSON schema v5; persistent world seed, variable server-owned plot coordinates; v3/v4 fixed plot saves migrate.
- World: seeded biome sites, streamed chunks; shared square bounds ±160; server snapshot is seed authority.
- Tests: xUnit `Tests/StorybookFarm.Tests.csproj`; Unity EditMode `Client/Assets/Tests/EditMode`.
- Product/art references: `Docs/FULL_GAME_PLAN.md`, `Docs/ART_DIRECTION.md`, `Docs/DEBUG_AND_POLISH_PLAN.md`, `Art/ArtDirections.png`.
- No git repo. Preserve `Artifacts/Windows`; use `Artifacts/Windows-review` for review builds.
- Keep loopback-only; never persist tokens; compilation/build is not visual sign-off.