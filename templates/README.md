# Templates

This directory is the template repository EnJiin renders project
workspaces from.

```
templates/
├── packs/       JSON pack definitions (which files to generate per selection)
└── markdown/    Markdown templates with {{Token}} placeholders
```

## Packs

A pack matches a genre/scale selection and lists the files it renders
into `ProjectDocumentation/`:

```json
{
  "id": "fantasy-rpg-aaa",
  "name": "Fantasy RPG - AAA scale",
  "description": "...",
  "match": { "genres": ["Rpg"], "scales": ["Aaa", "Large"] },
  "files": [
    { "path": "game/architecture.md", "template": "architecture" }
  ]
}
```

- `match.genres` / `match.scales` are optional; omitting or emptying one
  makes it a wildcard.
- Selection precedence: genre + scale > genre only > scale only >
  wildcard. The `base` pack is the final fallback for unmatched
  combinations.
- `path` is relative to `ProjectDocumentation/` and must stay inside it.
- `template` refers to a markdown template id (the file name under
  `markdown/` without extension).

## Markdown templates

Templates use `{{Token}}` placeholders. Unknown tokens are left
untouched, so partially authored templates still render.

The token catalogue (documented on `TemplateRenderer` in
`GameStudio.Infrastructure`):

- **Project tokens** (available everywhere): `ProjectName`,
  `ProjectSlug`, `Genre`, `Scale`, `Engine`, `Perspective`,
  `Multiplayer`, `Complexity`, `VisualStyle`, `Platforms`,
  `TargetAudience`, `TargetPerformance`, `CreatedDate`, `Date`,
  `PackName`
- **Character tokens**: `CharacterName`, `CharacterSlug`,
  `CharacterRole`, `CharacterAge`, `CharacterIsPlayable`,
  `CharacterSummary`
- **Relationship tokens**: `SourceCharacterName`,
  `TargetCharacterName`, `SourceCharacterSlug`, `TargetCharacterSlug`,
  `RelationshipType`, `RelationshipSentiment`, `SourcePerspective`
- **World entry tokens**: `EntryName`, `EntrySlug`, `EntrySummary`
- **Asset tokens**: `AssetName`, `AssetCategory`, `AssetStatus`,
  `AssetDescription`, `AssetRequirements`, `AssetNotes`
- **Folder readme tokens** (injected by the generator): `FolderName`,
  `FolderPurpose`

Templates are intentionally placeholder-driven: they structure the
work, the author fills it in.

## Validating

Run the validator from the repository root:

```bash
dotnet run --project tools/GameStudio.TemplateValidator -- templates
```

It fails the build-style check on missing templates, broken pack
references, path escapes and unknown tokens.
