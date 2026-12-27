# INARI Chinese Translation QA Report — PASS (0 errors)

- Generated: `2026-12-27T01:33:14`
- Keys: `977 / 977`
- Errors: **0** | Warnings: **3**

## Per-Table Summary

| Table | Expected | Actual | Non-Empty zh-CN | zh-CN Chars | Errors | Warnings |
|---|---:|---:|---:|---:|---:|---:|
| `BarkTable` | 38 | 38 | 24 | 931 | 0 | 0 |
| `DialogueTable` | 551 | 551 | 521 | 12723 | 0 | 0 |
| `ItemTable` | 115 | 115 | 111 | 5632 | 0 | 1 |
| `ReportTable` | 25 | 25 | 25 | 466 | 0 | 2 |
| `TutorialTable` | 124 | 124 | 113 | 3190 | 0 | 0 |
| `UITable` | 124 | 124 | 124 | 829 | 0 | 0 |

## Warning Breakdown

- `REPORT_LINE_LENGTH`: 2
- `TAG_DELTA_SOFT`: 1

## Warnings (Review Recommended)

- **[TAG_DELTA_SOFT]** `ItemTable` / `safety_guidelines_journal_p1_common_2`: Tag count differs from ko (waitfor or matches alt locale): src={}, zh={'b': 5, '/b': 5}
- **[REPORT_LINE_LENGTH]** `ReportTable` / `REPORT_6424D5_BODY`: ReportTable line length 33ch (>28ch; relies on runtime CJK wrap patch): '疑似佳奈惠公主之魂的发光体已被死神躯体吸收。佳奈惠公主，推定死亡。'
- **[REPORT_LINE_LENGTH]** `ReportTable` / `REPORT_A4CC90_BODY`: ReportTable line length 33ch (>28ch; relies on runtime CJK wrap patch): '死神，与佳奈惠公主遭遇。于琴川区方向8号站台激战后坠落。推定死亡。'
