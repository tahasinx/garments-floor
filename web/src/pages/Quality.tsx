import { CircleCheck, CircleX, Wrench } from 'lucide-react';
import { useState } from 'react';
import { call, useApi, type Bundle, type Defect, type Inspection, type Order, type Quality as QualityData } from '../api';
import type { Key } from '../messages';
import { Field, Figure, Head, Loaded, NumberInput, submit, Tag, useAction, useCan, useWords } from '../ui';

const types = ['brokenStitch', 'skippedStitch', 'openSeam', 'unevenHem', 'puckering', 'stain', 'shade', 'label'];

export function Quality() {
  const w = useWords();
  const canInspect = useCan('quality');
  const [days, setDays] = useState(7);
  const page = useApi<QualityData>(`/quality?days=${days}`, ['quality', 'line']);
  const fix = useAction();
  return <><Head title={w.t('quality.title')}><div className="tabs" role="group">{[1, 7, 30].map((n) => <button key={n} aria-pressed={days === n} onClick={() => setDays(n)}>{n === 1 ? w.t('quality.today') : w.t('quality.days', { n })}</button>)}</div></Head>
    <Loaded from={page}>{(q) => { const most = Math.max(1, ...q.byType.map((t) => t.pieces)); return <>
      <dl className="figures"><Figure label={w.t('quality.rate')} value={w.n(q.perHundred)} /><Figure label={w.t('quality.faults')} value={w.n(q.defects)} /><Figure label={w.t('quality.sewn')} value={w.n(q.sewn)} /><Figure label={w.t('quality.open')} value={w.n(q.open.reduce((a, d) => a + d.pieces, 0))} /></dl>
      <div className="split">
        <section className="card"><h2>{w.t('quality.byType')}</h2><ul className="bars">{q.byType.map((t) => <li key={t.key}><span>{w.t(`defect.${t.key}` as Key)}</span><div className="track"><i style={{ width: `${(t.pieces / most) * 100}%` }} /></div><b>{w.n(t.pieces)}</b></li>)}</ul></section>
        <section className="card"><h2>{w.t('quality.byOperator')}</h2><p className="soft">{w.t('quality.byOperatorHint')}</p><ul className="rows">{q.byOperator.slice(0, 6).map((p) => <li key={p.code}><div><b>{w.text(p.name)}</b><small>{p.code}, {w.text(p.line)}</small></div><span>{w.n(p.perHundred)}</span></li>)}</ul></section>
      </div>
      <div className="split">
        <section className="card"><h2>{w.t('quality.open')}</h2>{fix.note}{q.open.length === 0 ? <p className="soft">{w.t('quality.noOpen')}</p> : <ul className="rows">{q.open.map((d) => <li key={d.id}><div><b>{w.t(`defect.${d.type}` as Key)}, {w.t('cut.pieces', { n: d.pieces })}</b><small>{d.bundleCode}, {w.text(d.operation)}, {w.text(d.line)}</small></div>
          {canInspect && <button className="btn" disabled={fix.busy} onClick={() => fix.run(async () => { await call('POST', `/defects/${d.id}/rework`); await page.reload(); })}><Wrench />{w.t('quality.repaired')}</button>}</li>)}</ul>}</section>
        {canInspect && <Record />}
      </div>
      <section className="card"><h2>{w.t('quality.final')}</h2>{canInspect && <Inspect />}<ul className="rows">{q.inspections.map((i) => <li key={i.id}><div><b>{i.orderNumber}</b><small>{w.day(i.at)}, {w.t('quality.checked', { n: i.sample, lot: i.lot })}</small></div>
        <small>{w.t('quality.critical')} {w.n(i.critical)}, {w.t('quality.major')} {w.n(i.major)}/{w.n(i.majorAccept)}, {w.t('quality.minor')} {w.n(i.minor)}/{w.n(i.minorAccept)}</small>
        {i.passed ? <Tag tone="good" icon={CircleCheck}>{w.t('quality.passed')}</Tag> : <Tag tone="bad" icon={CircleX}>{w.t('quality.failed')}</Tag>}</li>)}</ul></section>
    </>; }}</Loaded></>;
}

function Record() {
  const w = useWords();
  const [code, setCode] = useState('');
  const [opened, setOpened] = useState<string | null>(null);
  const [step, setStep] = useState(0);
  const [type, setType] = useState(types[0]!);
  const [pieces, setPieces] = useState(1);
  const bundle = useApi<Bundle>(opened && `/bundles/${encodeURIComponent(opened)}`);
  const { busy, run, note } = useAction();
  const sewn = bundle.data?.steps.filter((s) => s.good > 0) ?? [];
  const save = () => run(async () => {
    const d = await call<Defect>('POST', '/defects', { bundleCode: opened, sequence: step || sewn[0]?.sequence || 0, type, pieces: pieces || 0 });
    setCode(''); setOpened(null); setPieces(1); setStep(0);
    return w.t('quality.saved', { name: w.text(d.operator) });
  });
  return <section className="card"><h2>{w.t('quality.record')}</h2>
    <form className="inline" onSubmit={submit(() => setOpened(code.trim().toUpperCase() || null))}><Field label={w.t('scan.code')}><input required value={code} onChange={(e) => setCode(e.target.value)} autoComplete="off" /></Field><button className="btn">{w.t('scan.find')}</button></form>
    {opened && <Loaded from={bundle}>{(b) => <form onSubmit={submit(save)}><p className="soft">{b.code}, {w.text(b.style)}, {b.size}</p>
      <Field label={w.t('scan.step')}><select value={step || sewn[0]?.sequence} onChange={(e) => setStep(Number(e.target.value))}>{sewn.map((s) => <option key={s.sequence} value={s.sequence}>{w.text(s.name)}</option>)}</select></Field>
      <div className="pair"><Field label={w.t('quality.type')}><select value={type} onChange={(e) => setType(e.target.value)}>{types.map((t) => <option key={t} value={t}>{w.t(`defect.${t}` as Key)}</option>)}</select></Field><Field label={w.t('quality.pieces')}><NumberInput min={1} value={pieces} onChange={setPieces} /></Field></div>
      <button className="btn main" disabled={busy}>{w.t('quality.save')}</button></form>}</Loaded>}
    {note}</section>;
}

function Inspect() {
  const w = useWords();
  const orders = useApi<Order[]>('/orders');
  const [form, setForm] = useState({ orderId: 0, lot: 500, critical: 0, major: 0, minor: 0 });
  const plan = useApi<{ sample: number; majorAccept: number; minorAccept: number }>(form.lot >= 2 ? `/inspections/plan?lot=${form.lot}` : null);
  const { busy, run, note } = useAction();
  const packed = orders.data?.filter((o) => o.packed > 0) ?? [];
  return <form onSubmit={submit(() => run(async () => {
    const i = await call<Inspection>('POST', '/inspections', { ...form, orderId: form.orderId || packed[0]?.id || 0, lot: form.lot || 0, critical: form.critical || 0, major: form.major || 0, minor: form.minor || 0 });
    setForm({ ...form, critical: 0, major: 0, minor: 0 });
    return `${i.orderNumber}: ${w.t(i.passed ? 'quality.passed' : 'quality.failed')}`;
  }))}><div className="grid small">
      <Field label={w.t('orders.order')}><select value={form.orderId || packed[0]?.id} onChange={(e) => setForm({ ...form, orderId: Number(e.target.value) })}>{packed.map((o) => <option key={o.id} value={o.id}>{o.number}</option>)}</select></Field>
      <Field label={w.t('quality.lot')}><NumberInput min={2} value={form.lot} onChange={(lot) => setForm({ ...form, lot })} /></Field>
      {(['critical', 'major', 'minor'] as const).map((k) => <Field key={k} label={w.t(`quality.${k}`)}><NumberInput value={form[k]} onChange={(v) => setForm({ ...form, [k]: v })} /></Field>)}
    </div>{plan.data && <p className="soft">{w.t('quality.sample', { n: plan.data.sample, major: plan.data.majorAccept, minor: plan.data.minorAccept })}</p>}
    <button className="btn main" disabled={busy}>{w.t('quality.inspect')}</button>{note}</form>;
}
