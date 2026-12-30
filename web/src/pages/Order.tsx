import { ArrowLeft, CalendarCog, Plus, Scissors, Tickets as TicketsIcon, Trash2 } from 'lucide-react';
import { useState } from 'react';
import { Link, useParams } from 'react-router';
import { call, useApi, type Colour, type Lay, type OrderDetail } from '../api';
import { Dialog, Field, Figure, Head, Loaded, NumberInput, submit, useAction, useCan, useWords } from '../ui';
import { RiskTag, Stages } from './Orders';

export function Order() {
  const w = useWords();
  const { id } = useParams();
  const page = useApi<OrderDetail>(`/orders/${id}`, ['orders', 'line', 'quality']);
  const canPack = useCan('supervisor');
  const canMove = useCan();
  const [moving, setMoving] = useState(false);
  return <Loaded from={page}>{(d) => { const o = d.order; return <>
    <Link className="back" to="/orders"><ArrowLeft />{w.t('orders.title')}</Link>
    <Head title={o.number} lead={<>{o.buyer}, {w.text(o.style)}</>}><RiskTag risk={o.risk} /></Head>
    <dl className="figures">
      <Figure label={w.t('stage.ordered')} value={w.n(o.pieces)} more={[o.rejected > 0 && w.t('order.rejected', { n: o.rejected }), o.inRework > 0 && w.t('order.rework', { n: o.inRework })].filter(Boolean).join(', ')} />
      <Figure label={w.t('orders.shipDate')} value={w.day(o.shipOn)} more={canMove && <button className="link" onClick={() => setMoving(true)}><CalendarCog />{w.t('order.changeDate')}</button>} />
      <Figure label={w.t('orders.ready')} value={o.readyOn ? w.day(o.readyOn) : '–'} more={o.readyOn ? undefined : w.t('orders.noDate')} />
    </dl>
    {moving && <ShipDate id={o.id} now={o.shipOn} onClose={() => setMoving(false)} onDone={page.set} />}
    <section className="card"><h2>{w.t('orders.progress')}</h2><Stages order={o} /></section>
    {canPack && o.sewn > 0 && <section className="card"><h2>{w.t('order.move')}</h2><div className="pair">
      <Move key={`f${d.canFinish}`} id={o.id} stage="finished" label={w.t('order.finish')} free={d.canFinish} onDone={page.set} />
      <Move key={`p${d.canPack}`} id={o.id} stage="packed" label={w.t('order.pack')} free={d.canPack} onDone={page.set} />
    </div></section>}
    {d.colours.map((c) => <ColourCard key={c.colour.en} order={o.id} colour={c} lays={d.lays.filter((l) => l.colour.en === c.colour.en)} onDone={page.set} />)}
  </>; }}</Loaded>;
}

function ShipDate({ id, now, onClose, onDone }: { id: number; now: string; onClose: () => void; onDone: (d: OrderDetail) => void }) {
  const w = useWords();
  const [shipOn, setShipOn] = useState(now);
  const { busy, run, note } = useAction();
  return <Dialog title={w.t('order.changeDate')} onClose={onClose}><form onSubmit={submit(() => run(async () => { onDone(await call('PUT', `/orders/${id}/ship-date`, { shipOn })); onClose(); }))}>
    <Field label={w.t('orders.shipDate')}><input type="date" required value={shipOn} onChange={(e) => setShipOn(e.target.value)} /></Field>{note}
    <div className="between"><button type="button" className="btn quiet" onClick={onClose}>{w.t('common.cancel')}</button><button className="btn main" disabled={busy}>{w.t('order.save')}</button></div></form></Dialog>;
}

function Move({ id, stage, label, free, onDone }: { id: number; stage: string; label: string; free: number; onDone: (d: OrderDetail) => void }) {
  const w = useWords();
  const [pieces, setPieces] = useState(free);
  const { busy, run, note } = useAction();
  return <form className="inline" onSubmit={submit(() => run(async () => onDone(await call('POST', `/orders/${id}/stages`, { stage, pieces: pieces || 0 }))))}>
    <Field label={label} hint={w.t('order.upTo', { n: free })}><NumberInput value={pieces} onChange={setPieces} /></Field>
    <button className="btn" disabled={busy || free === 0}>{w.t('order.save')}</button>{note}
  </form>;
}

function ColourCard({ order, colour: c, lays, onDone }: { order: number; colour: Colour; lays: Lay[]; onDone: (d: OrderDetail) => void }) {
  const w = useWords();
  const canCut = useCan('cutting');
  const [plies, setPlies] = useState(80);
  const [garments, setGarments] = useState(8);
  const [cutting, setCutting] = useState<Lay | null>(null);
  const { busy, run, note } = useAction();
  const open = !lays.some((l) => l.cutAt);
  return <section className="card">
    <div className="ticket-head"><i className="swatch" style={{ background: c.swatch }} /><h2>{w.text(c.colour)}</h2></div>
    <div className="scroll"><table><thead><tr>{c.sizes.map((s) => <th key={s.size} className="num">{s.size}</th>)}<th className="num">{w.t('order.total')}</th></tr></thead><tbody><tr>{c.sizes.map((s) => <td key={s.size} className="num">{w.n(s.pieces)}</td>)}<td className="num"><b>{w.n(c.sizes.reduce((a, s) => a + s.pieces, 0))}</b></td></tr></tbody></table></div>
    <h3>{w.t('cut.title')}</h3>
    {lays.length === 0 && <p className="soft">{w.t('cut.none')}</p>}
    <ul className="lays">{lays.map((l) => <li key={l.id}>
      <div className="plies" aria-hidden="true">{Array.from({ length: Math.max(2, Math.round(l.plies / 9)) }, (_, i) => <i key={i} style={{ background: c.swatch }} />)}</div>
      <div><b>{w.t('cut.lay', { n: l.number })}</b><small>{w.t('cut.plies', { n: l.plies })}, {w.t('cut.pieces', { n: l.pieces })}</small></div>
      <span className="marker">{l.marker.map((m) => <span key={m.size}>{m.size}×{w.n(m.pieces)}</span>)}</span>
      {l.cutAt ? <Link className="btn quiet" to={`/orders/${order}/lays/${l.id}`}><TicketsIcon />{w.t('cut.tickets', { n: l.bundles })}</Link> : canCut && <button className="btn" onClick={() => setCutting(l)}><Scissors />{w.t('cut.cut')}</button>}
    </li>)}</ul>
    {canCut && open && <form className="inline" onSubmit={submit(() => run(async () => onDone(await call('POST', `/orders/${order}/plan`, { colour: c.colour.en, maxPlies: plies || 0, maxGarments: garments || 0 }))))}>
      <Field label={w.t('cut.maxPlies')}><NumberInput min={1} max={300} value={plies} onChange={setPlies} /></Field>
      <Field label={w.t('cut.maxGarments')}><NumberInput min={1} max={24} value={garments} onChange={setGarments} /></Field>
      <button className="btn" disabled={busy}>{w.t(lays.length ? 'cut.replan' : 'cut.plan')}</button>{note}
    </form>}
    {cutting && <CutDialog order={order} lay={cutting} onClose={() => setCutting(null)} onDone={(d) => { onDone(d); setCutting(null); }} />}
  </section>;
}

function CutDialog({ order, lay, onClose, onDone }: { order: number; lay: Lay; onClose: () => void; onDone: (d: OrderDetail) => void }) {
  const w = useWords();
  const [rolls, setRolls] = useState([{ rollNumber: '', shade: 'A', plies: lay.plies }]);
  const [size, setSize] = useState(20);
  const { busy, run, note } = useAction();
  const edit = (i: number, change: Partial<(typeof rolls)[number]>) => setRolls(rolls.map((r, k) => (k === i ? { ...r, ...change } : r)));
  const sum = rolls.reduce((a, r) => a + (r.plies || 0), 0);
  return <Dialog title={w.t('cut.rollsTitle')} onClose={onClose}><p className="soft">{w.t('cut.rollsHint', { n: lay.plies })}</p>
    <form onSubmit={submit(() => run(async () => onDone(await call('POST', `/orders/${order}/lays/${lay.id}/cut`, { rolls: rolls.map((r) => ({ ...r, plies: r.plies || 0 })), maxPieces: size || 0 }))))}>
      {rolls.map((r, i) => <div className="roll" key={i}>
        <Field label={w.t('bundle.roll')}><input required value={r.rollNumber} onChange={(e) => edit(i, { rollNumber: e.target.value })} /></Field>
        <Field label={w.t('bundle.shade')}><input required value={r.shade} onChange={(e) => edit(i, { shade: e.target.value })} /></Field>
        <Field label={w.t('cut.rollPlies')}><NumberInput min={1} value={r.plies} onChange={(v) => edit(i, { plies: v })} /></Field>
        <button type="button" className="btn quiet square" disabled={rolls.length === 1} aria-label={w.t('cut.remove')} onClick={() => setRolls(rolls.filter((_, k) => k !== i))}><Trash2 /></button>
      </div>)}
      <div className="between"><button type="button" className="btn quiet" onClick={() => setRolls([...rolls, { rollNumber: '', shade: 'A', plies: Math.max(1, lay.plies - sum) }])}><Plus />{w.t('cut.addRoll')}</button><b className={sum === lay.plies ? 'good' : 'bad'}>{w.n(sum)} / {w.n(lay.plies)}</b></div>
      <Field label={w.t('cut.bundleSize')}><NumberInput min={1} value={size} onChange={setSize} /></Field>
      {note}
      <div className="between"><button type="button" className="btn quiet" onClick={onClose}>{w.t('common.cancel')}</button><button className="btn main" disabled={busy}><Scissors />{w.t('cut.confirm')}</button></div>
    </form></Dialog>;
}
