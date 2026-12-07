# G11 job-variant data (draft, not yet packaged)

Generated 2026-12-04 by the G11 line; real variant / substitution-level data for the `fork_vslot` / `fork_variant` system. **Not wired into any build, not tested in game.**

- `data/` — 2da tables and `feats.tsv` (feat ids 28480–28659 are registered to G11). Merge of Claude's own tables and audited DeepSeek drafts.
- `not-shipped/` — DeepSeek tables with placeholders (`NEED`/`unsure`) or wrong semantics; kept for reference only.
- `scripts/` — generators/checkers. They read absolute paths under the maintainer's workspace (`專案資料/class_port/...`), so they are reference copies, not runnable from the repo.
- `data/fork_terrain.rubble.2da` is a fragment to merge into the build's `fork_terrain.2da`.
- `data/fork_feat_terrain.2da` needs `ForkFeatTerrain` (zh-api).

See the workspace file `專案資料/打包需求-G11.md` for the packaging checklist.
