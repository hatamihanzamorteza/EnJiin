# Templates

How the template system works and how to extend it. The file format
reference lives in `templates/README.md`.

## From selection to workspace

When a project is created (wizard step 5 or `POST /api/v1/projects`):

1. The wizard data becomes a `CreateProjectCommand`.
2. The application layer validates, creates the `GameProject` aggregate
   and persists it.
3. `IDocumentationGenerator` builds the workspace under
   `generated_projects/<slug>/`:
   - project `README.md` and `project.json` manifest,
   - the thirteen documentation folders plus six asset folders, each
     with a folder README,
   - the files of the matching template pack, rendered with the
     project's tokens.
4. Every written file is registered in `documentation_entries`.

Pack selection matches genre and scale, preferring the most specific
pack; the `base` pack is the wildcard fallback.

## Example

Selection:

```
Genre:       Fantasy RPG
Scale:       AAA
Perspective: Third person
Multiplayer: No
```

matches `templates/packs/fantasy-rpg-aaa.json` and generates, among
others:

```
ProjectDocumentation/
└── game/
    ├── architecture.md
    ├── gameplay_rules.md
    ├── art_direction.md
    ├── character_template.md
    ├── production_plan.md
    ├── audio_direction.md
    ├── world_lore.md
    ├── combat_design.md
    ├── progression_design.md
    ├── faction_design.md
    └── narrative_structure.md
```

## Adding a pack

1. Author the markdown templates under `templates/markdown/`.
2. Add a pack JSON under `templates/packs/` that matches a genre/scale
   combination and lists the files.
3. Validate:

```bash
dotnet run --project tools/GameStudio.TemplateValidator -- templates
```

4. Create a project with a matching selection and inspect the result
   under `generated_projects/`.

## Regeneration

The *Regenerate structure* action re-renders the structural files
(project readme, manifest, folder readmes, pack files) and replaces
their registry entries. Character, relationship, world and asset files
are never touched by regeneration - they are user-authored content.
