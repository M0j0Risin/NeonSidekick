# The embedded catalog

The models NeonSidekick can download and run itself, one JSON file per Hugging Face repository, at `<owner>/<repo>.json`. The files are built into the exe; the GGUFs are downloaded from Hugging Face into the home's `models/llm/` at install. Keep them with `tools/ModelCatalog.cs` (commands in [docs/BUILD.md](../../../docs/BUILD.md#adding-an-embedded-model)).

No uncensored build is built in: `/hf` installs one into your catalog.

## The file

```json
{
  "repository": "unsloth/gemma-4-12b-it-GGUF",
  "revision": "<the 40-hex commit every file is pinned to>",
  "display": "Gemma 4 12B",
  "card": "Gemma 4",
  "mmproj": { "name": "mmproj-F16.gguf", "bytes": 175115840, "sha256": "<64 hex>" },
  "drafter": { "name": "mtp-gemma-4-12b-it.gguf", "bytes": 465109248, "sha256": "<64 hex>" },
  "notes": "Why a file was left out, a projector picked, a sampling chosen.",
  "builds": [
    { "id": "gemma-4-12b", "quant": "UD-Q4_K_XL", "file": { "name": "gemma-4-12b-it-UD-Q4_K_XL.gguf", "bytes": 7366423360, "sha256": "<64 hex>" } }
  ]
}
```

- `card` names a card in [`../sampling-cards.json`](../sampling-cards.json); the launch's temperature, top_p and top_k are its thinking set.
- The builds of one repository share its projector and drafter. A drafter's `"kind"` is `mtp` (the default) or `dflash`.
- Optional: `"mtpHead": true` (the weights carry their own MTP head), `"toolCalls": false`, `"nvfp4": true` (a Mac leaves the build out), `"uncensored": true` (an `/hf` install writes it when the repository's id or tags say uncensored; a name or repository with uncensored, abliterated or heretic needs none). A build may set its own `"display"`.
- A build may set its own `"revision"` (its weights pinned at another commit than the file's; the projector and drafter stay at the file's) and its own `"nvfp4"`. An install from `/hf` writes these when a repository's builds differ; `update` moves every build to the file's commit.
- A split quant lists `"parts"` (each `name`, `bytes`, `sha256`, the first `-00001-of-…` part first) in place of `"file"`; a name keeps its folder in the repository.
- `<home>/models/llm/_catalog/builds.json` overrides one build's name (its alias), `mmproj` and `drafter`, that build only, built-ins too; the model page writes it.
- `"mmproj"` may be left out for a text-only model; `"sampling"` (`name`, `thinking`, optional `noThinking`, `source`) may stand in for `"card"`. Both serve your own catalog, `<home>/models/llm/_catalog/`, which `/hf` installs write in this format.
- The order is computed: by name, then the weights' size, smallest first.

## Rules

Checked when the app loads the files, and by `EmbeddedCatalogFileTests`: the repository is `owner/name` and the file sits at `<owner>/<name>.json`; each revision is 40 hex; a file name is a relative path no disk refuses; an own card's values are in range; every SHA-256 is 64 lowercase hex and every size above zero; ids are unique, lowercase, and never `_shared` or `_catalog`; the card is known (or the file carries its own sampling); a split has two parts or more. A file or build that breaks one is left out with a warning in the log, never fatal.
