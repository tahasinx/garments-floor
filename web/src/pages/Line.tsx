import { ArrowLeft, ArrowRight, CirclePause, CirclePlay, Hourglass, SkipForward, UsersRound } from 'lucide-react';
import { useState } from 'react';
import { Link, useParams } from 'react-router';
import { call, useApi, type Hour, type Learning, type LineDetail, type Rebalance } from '../api';
import { LineStrip } from '../LineStrip';
import type { Key } from '../messages';
import { Dialog, Figure, Head, Loaded, useAction, useCan, useWords } from '../ui';
import { Pace } from './Floor';

const reasons = ['machine', 'material', 'power', 'quality', 'changeover', 'absence'];

function Hours({ hours }: { hours: Hour[] }) {
  const w = useWords();
  const top = Math.max(1, ...hours.flatMap((h) => [h.made, h.target])) * 1.12;
  return <figure className="hours"><div className="plot">{hours.map((h) => <div key={h.from} className={h.current ? 'current' : h.made < h.target ? 'under' : ''} tabIndex={0}
    title={`${w.clock(h.from)}: ${w.n(h.made)} (${w.t('line.targetWord')} ${w.n(h.target)})`}>
    <div className="col"><i style={{ height: `${(h.made / top) * 100}%` }}><b>{w.n(h.made)}</b></i><s style={{ bottom: `${(h.target / top) * 100}%` }} /></div>
    <span>{w.clock(h.from)}{h.current && <small>{w.t('line.now')}</small>}</span>
  </div>)}</div>
    <figcaption><i className="key bar" />{w.t('line.pieces')} <i className="key dash" />{w.t('line.targetWord')}</figcaption></figure>;
}

function Curve({ learning: l }: { learning: Learning }) {
  const w = useWords();
  const top = Math.ceil(Math.max(l.level, ...l.done, ...l.expected) * 5) / 5;
  const x = (i: number) => 44 + (i * 400) / Math.max(1, l.expected.length - 1);
  const y = (v: number) => 150 - (v / top) * 135;
  return <figure className="curve"><svg viewBox="0 0 470 185" role="img" aria-label={`${w.t('line.learning')}: ${l.done.map((v, i) => `${w.t('line.dayN', { n: i + 1 })} ${w.percent(v)}`).join(', ')}`}>
    {[0, top / 2, top].map((v) => <g key={v}><line x1="44" x2="452" y1={y(v)} y2={y(v)} className="grid-line" /><text x="38" y={y(v) + 4} textAnchor="end">{w.percent(v)}</text></g>)}
    <polyline points={l.expected.map((v, i) => `${x(i)},${y(v)}`).join(' ')} className="expected" />
    {l.done.map((v, i) => <circle key={i} cx={x(i)} cy={y(v)} r="4.5"><title>{`${w.t('line.dayN', { n: i + 1 })}: ${w.percent(v)}`}</title></circle>)}
    {l.expected.map((_, i) => (i % 2 === 0 ? <text key={i} x={x(i)} y="172" textAnchor="middle">{w.n(i + 1)}</text> : null))}
  </svg><figcaption>{w.t('line.learningText', { n: w.percent(l.level) })}</figcaption></figure>;
}

function Seating({ id, onDone }: { id: string; onDone: (d: LineDetail) => void }) {
  const w = useWords();
  const canSeat = useCan('supervisor');
  const [plan, setPlan] = useState<Rebalance | null>(null);
  const { busy, run, note } = useAction();
  const top = plan ? Math.max(...plan.steps.flatMap((s) => [s.before, s.after])) : 1;
  return <section className="card"><div className="card-top"><div><h2>{w.t('move.title')}</h2><p>{w.t('move.lead')}</p></div>
    <button className="btn" disabled={busy} onClick={() => run(async () => { setPlan(await call<Rebalance>('GET', `/lines/${id}/rebalance`)); })}><UsersRound />{w.t('move.find')}</button></div>{note}
    {plan && (plan.moves.length === 0 ? <p className="soft">{w.t('move.none')}</p> : <div className="split">
      <div><p><b>{w.t('move.result', { before: Math.floor(plan.before), after: Math.floor(plan.after) })}</b></p><ul className="rows">{plan.moves.map((m) => <li key={m.operatorId}><div><b>{w.text(m.name)}</b><small>{m.code}, {w.t('move.speed', { n: w.percent(m.efficiency / 100) })}</small></div><small className="with-icon">{m.from ? w.text(m.from) : w.t('move.noSeat')}<ArrowRight />{w.text(m.to)}</small></li>)}</ul>
        {canSeat && <button className="btn main" disabled={busy} onClick={() => run(async () => { onDone(await call<LineDetail>('POST', `/lines/${id}/seats`, plan.moves.map((m) => ({ operatorId: m.operatorId, sequence: m.toSequence })))); setPlan(null); return w.t('move.applied'); })}>{w.t('move.apply')}</button>}</div>
      <div><ul className="capacity">{plan.steps.map((s) => <li key={s.sequence}><span>{w.text(s.name)}</span><div><div className="track faint"><i style={{ width: `${(s.before / top) * 100}%` }} /></div><div className="track"><i style={{ width: `${(s.after / top) * 100}%` }} /></div></div><b className="num">{Math.floor(s.before) !== Math.floor(s.after) && <small>{w.n(Math.floor(s.before))} → </small>}{w.n(Math.floor(s.after))}</b>{s.after === plan.after && <Hourglass aria-label={w.t('line.slowest')} />}</li>)}</ul>
        <p className="legend"><i className="key faint-key" />{w.t('move.now')} <i className="key" />{w.t('move.then')}, {w.t('balance.perHour').toLowerCase()}</p></div></div>)}
  </section>;
}

export function Line() {
  const w = useWords();
  const { id } = useParams();
  const canRun = useCan('supervisor');
  const [asking, setAsking] = useState<'why' | 'machine' | 'next' | null>(null);
  const { busy, run, note } = useAction();
  const page = useApi<LineDetail>(`/lines/${id}`, ['line'], Number(id));
  const change = (method: string, path: string, body?: unknown) => run(async () => page.set(await call<LineDetail>(method, path, body)));
  const stop = (reason: string, machineId?: number) => { setAsking(null); void change('POST', `/lines/${id}/stop`, { reason, machineId }); };
  return <Loaded from={page}>{({ line: l, balancedPerHour, people, stoppages, machines, learning, next }) => {
    const now = l.stopped && stoppages[0] ? new Date(Date.parse(l.stopped.from) + stoppages[0].minutes * 60000).toISOString() : new Date().toISOString();
    const step = (sequence: number | null) => l.steps.find((s) => s.sequence === sequence);
    return <>
      <Link className="back" to="/floor"><ArrowLeft />{w.t('floor.title')}</Link>
      <Head title={w.text(l.name)} lead={l.style ? <>{w.text(l.style)}, {l.buyer} {l.orderNumber}</> : w.t('line.idle')}>
        <Pace line={l} now={now} />
        {canRun && (l.stopped
          ? <button className="btn main" disabled={busy} onClick={() => change('POST', `/lines/${id}/resume`)}><CirclePlay />{w.t('line.resume')}</button>
          : <button className="btn danger" onClick={() => setAsking('why')}><CirclePause />{w.t('line.stop')}</button>)}
      </Head>
      {note}
      {next && <section className="card start"><p><b>{w.t('line.next', { number: next.number, n: next.pieces })}</b><small>{w.text(next.style)}</small></p>{canRun && <button className="btn" onClick={() => setAsking('next')}><SkipForward />{w.t('line.nextStart', { number: next.number })}</button>}</section>}
      {l.orderId && <><dl className="figures">
        <Figure label={w.t('line.made')} value={w.n(l.made)} more={w.t('line.target', { n: l.targetNow })} />
        <Figure label={w.t('line.efficiency')} value={w.percent(l.efficiency)} more={<>{w.t('line.running')} {w.percent(l.efficiencyRunning)}</>} />
        <Figure label={w.t('line.lost')} value={w.t('line.minutes', { n: l.stoppedMinutes })} />
        <Figure label={w.t('line.best')} value={balancedPerHour === null ? '–' : w.n(Math.floor(balancedPerHour))} more={w.t('line.bestHint')} />
      </dl>
      <section className="card"><h2>{w.t('line.steps')}</h2><LineStrip steps={l.steps} stopped={!!l.stopped} /></section>
      <div className="split">
        <section className="card"><h2>{w.t('line.hourly')}</h2><Hours hours={l.hours} /></section>
        {learning && <section className="card"><h2>{w.t('line.learning')}</h2><Curve learning={learning} /></section>}
      </div>
      <Seating id={id!} onDone={page.set} /></>}
      <section className="card"><h2>{w.t('line.stops')}</h2>
        {stoppages.length === 0 ? <p className="soft">{w.t('line.noStops')}</p> : <ul className="rows">{stoppages.map((s) => <li key={s.from}><div><b>{w.t(`stop.${s.reason}` as Key)}{s.machine && ` ${s.machine}`}</b><small>{w.time(s.from)} – {s.to ? w.time(s.to) : w.t('line.ongoing')}</small></div><span>{w.t('line.minutes', { n: s.minutes })}</span></li>)}</ul>}
      </section>
      <section className="card"><h2>{w.t('line.people')}</h2>{canRun && <p className="soft">{w.t('line.peopleHint')}</p>}
        <ul className="people">{people.map((p) => <li key={p.id}><label><input type="checkbox" checked={p.present} disabled={!canRun || busy} onChange={(e) => change('PUT', `/operators/${p.id}/present`, { present: e.target.checked })} /><span className="stack"><b>{w.text(p.name)}</b><small>{p.code}{step(p.seat) && `, ${w.t('line.seat', { step: w.text(step(p.seat)!.name) })}`}</small></span></label><span>{w.t('cut.pieces', { n: p.pieces })}</span></li>)}</ul>
      </section>
      {asking === 'why' && <Dialog title={w.t('line.why')} onClose={() => setAsking(null)}>
        <div className="choices">{reasons.map((r) => <button key={r} className="btn" onClick={() => (r === 'machine' && machines.length > 0 ? setAsking('machine') : stop(r))}>{w.t(`stop.${r}` as Key)}</button>)}</div>
        <button className="btn quiet" onClick={() => setAsking(null)}>{w.t('common.cancel')}</button>
      </Dialog>}
      {asking === 'machine' && <Dialog title={w.t('line.which')} onClose={() => setAsking(null)}>
        <div className="choices three">{machines.map((m) => <button key={m.id} className="btn" onClick={() => stop('machine', m.id)}><span className="stack"><b>{m.code}</b><small>{w.t(`machine.${m.kind}` as Key)}</small></span></button>)}</div>
        <button className="btn quiet" onClick={() => stop('machine')}>{w.t('line.unknownMachine')}</button>
      </Dialog>}
      {asking === 'next' && next && <Dialog title={w.t('line.nextStart', { number: next.number })} onClose={() => setAsking(null)}><p>{w.t('line.nextAsk', { number: next.number })}</p>
        <div className="between"><button className="btn quiet" onClick={() => setAsking(null)}>{w.t('common.cancel')}</button><button className="btn main" onClick={() => { setAsking(null); void change('POST', `/lines/${id}/next`); }}><SkipForward />{w.t('line.nextStart', { number: next.number })}</button></div></Dialog>}
    </>;
  }}</Loaded>;
}
