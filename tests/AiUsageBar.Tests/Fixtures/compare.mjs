// 用 usage-report 的解析程式計算同一批樣本的總量，供人工核對。
import { mkdtempSync, readFileSync, rmSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { DatabaseSync } from 'node:sqlite'

const { parseClaude, parseCodex, parseAgy } = await import(process.argv[2])
const here = import.meta.dirname
const since = new Date('2026-12-15T00:00:00Z')
const tmp = mkdtempSync(join(tmpdir(), 'agy-'))
const db = new DatabaseSync(join(tmp, 'conversation_summaries.db'))
db.exec(readFileSync(join(here, 'agy.sql'), 'utf8'))
db.close()
for (const r of [parseClaude(join(here, 'claude'), since), parseCodex(join(here, 'codex'), since), parseAgy(tmp, since)])
  console.log(r.cli, r.records.filter(x => x.ts >= since).reduce((s, x) => s + x.amount, 0), `略過 ${r.skippedLines}`)
rmSync(tmp, { recursive: true })
