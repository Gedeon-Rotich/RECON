RECON – Project Development Standards

1. Project Identity

Project name: RECON

Genre: Multiplayer tactical shooter

Target platforms:

- Android
- iOS (planned)

Game modes:

- Battle Royale
- Team Deathmatch

Camera modes:

- First-person
- Third-person

Graphics target: Realistic

2. Technical Standards

- Engine: Unity 3D
- Programming language: C#
- World scale: 1 Unity unit = 1 metre
- Reference aspect ratio: 16:9
- Orientation: Landscape
- Target frame rate: 60 FPS where hardware permits

Support different mobile screen sizes using responsive UI layouts.

3. Naming Conventions

- Scripts use PascalCase.
- Classes use PascalCase.
- Methods use PascalCase.
- Private fields use camelCase.
- Constants use descriptive uppercase names where appropriate.

All RECON gameplay scripts should use the RECON namespace.

4. Code Quality

- Avoid unnecessary duplicate scripts.
- Validate Inspector references.
- Handle null references safely.
- Keep scripts focused on one main responsibility.
- Avoid hardcoding values that should be configurable.
- Document important public methods.
- Test changes before considering features complete.

5. Multiplayer Standards

- Server-authoritative gameplay is preferred.
- The server must validate damage and important gameplay actions.
- Client input must not be trusted for authoritative game state.
- Health, ammunition and match state must synchronize correctly.
- Prevent clients from independently deciding authoritative match outcomes.

6. Mobile Performance

- Optimize textures and 3D models.
- Use object pooling for frequently created objects.
- Avoid unnecessary Update operations.
- Optimize lighting and shadows.
- Minimize garbage collection.
- Test on real Android devices.

7. Asset Standards

- Use legally licensed character models.
- Use properly licensed animations.
- Use original or licensed sound effects.
- Track third-party asset licenses.
- Keep imported assets organized.

8. Development Rule

A feature is not considered complete simply because its script exists.

It must:

1. Compile successfully.
2. Be connected to the correct Unity components.
3. Pass functional testing.
4. Be tested for multiplayer compatibility where applicable.
5. Be checked for mobile performance.
