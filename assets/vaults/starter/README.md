---
date: {{date:YYYY-MM-DD}}
tags:
  - obsidian-vault
  - protocol
---
# IMPORTANT: Protocol for this vault

## Working in this vault
- **Read this note before any work in the vault**, and again at the start of each new task in case it has changed. Its rules win over a tool's defaults. Where it says nothing, do what Obsidian does by default. If a rule is unclear, ask the user.
- **Give paths from the vault's root**, such as `Recipes/Stuffed mushrooms/stuffed-mushrooms-delish.md`. `<vault_root>` in the layout below stands for the vault's own folder and is never part of a path.
- **Put every note in the folder the layout gives it.** A folder that doesn't exist yet is created when the first note is written into it.
- **Adding a top-level folder:** in the same change, add it to the layout below and give it its own section with its naming and rules. Keep the rest of this note as it is.
- **Delete a note only when the user asks**, with `vault_delete`. If that tool isn't available, tell the user to delete the note in Obsidian. If a note looks wrong or out of date, point it out instead.
- **Leave `.obsidian` and `.trash` alone.** They belong to Obsidian.

## Vault layout
```
<vault_root>/
    ├── _Templates/       # Templates for new notes
    │   ├── Daily Note.md
    │   └── Recipe.md
    ├── Daily Notes/      # Daily notes, one per day
    │   └── <YYYY-MM-DD>.md
    ├── Recipes/          # Collected recipes, one subfolder per dish
    │   └── <Dish name>/
    │       └── <dish>-<source>.md   # One note per recipe, verified against its source page
    └── README.md         # IMPORTANT: Protocol for this vault
```

### `_Templates/`
The notes here are patterns for new notes, not content.
- **Don't change, move, or delete a template** unless the user asks, and don't count one as a daily note or a recipe.
- **`Daily Note.md`** is filled in by `vault_daily` or Obsidian, which replace its `{{...}}` codes when they create the note.
- **`Recipe.md`** is filled in by whoever writes the recipe. No `[...]` placeholder should be left in the finished note.

### `Daily Notes/`
Each day has one note: `Daily Notes/<YYYY-MM-DD>.md`.
- **Open, create, and append to daily notes with `vault_daily`**, not `vault_write`. It finds the day's note from the vault's Daily notes settings in Obsidian (folder, date format, and template), just as Obsidian does. If the note is missing, it creates it from `_Templates/Daily Note.md`.
- **Text added with `vault_daily` goes at the end of the note**, under `## Notes`.
- **Check the path `vault_daily` returns.** It should be in `Daily Notes/` and named `<YYYY-MM-DD>.md`. If it isn't, tell the user to set the folder to `Daily Notes` and the date format to `YYYY-MM-DD` in Obsidian's Daily notes settings, which the vault tools can't open.
- Use `vault_read` and `vault_write` by path only when you need to edit an existing daily note in place.

### `Recipes/`
Each dish has one subfolder, named after the dish in sentence case (e.g. `Recipes/Stuffed mushrooms/`). Save every collected recipe there as its own note, named **`<dish>-<source>.md`**: lowercase and hyphenated, ending with the source site (e.g. `Recipes/Stuffed mushrooms/stuffed-mushrooms-delish.md`).
- **Verify before saving.** Save a recipe only after fetching its source page and confirming that it has a complete ingredient list and clear, sequenced steps. If a page lacks either, drop that source and use another.
- **New dishes:** create a new subfolder under `Recipes/`, named after the dish. If the dish already has one, list its notes first and match them.
- **Duplicates:** don't save two versions of the same recipe from one site.
- **Two recipes from one site:** if a site has more than one recipe for the dish, use words from the recipe's title in place of `<dish>` (e.g. `creamy-au-gratin-potatoes-allrecipes.md`).
- **Note structure:** read `_Templates/Recipe.md` and write each recipe note from it. Replace every `[...]` placeholder, and keep all seven sections in the same order.
