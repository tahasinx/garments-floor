import { ArrowRight, CircleAlert, GripVertical, Save, Undo2 } from 'lucide-react';
import { useEffect, useLayoutEffect, useRef, useState, type CSSProperties, type PointerEvent as Press } from 'react';
import { Link } from 'react-router';
import { call, useApi, type Board, type Queue } from '../api';
import { Dialog, Field, Head, Loaded, NumberInput, submit, useAction, useCan, useWords } from '../ui';
import { RiskTag } from './Orders';

type Place = { orderId: number; line: number | null };
const DAY = 86_400_000;
const daysBetween = (from: string, to: string) => Math.round((Date.parse(to) - Date.parse(from)) / DAY);
const addDays = (day: string, n: number) => new Date(Date.parse(day) + n * DAY).toISOString().slice(0, 10);
export const queuesOf = (b: Board): Queue[] => b.lines.map((l) => ({ lineId: l.id, jobs: l.jobs.map(({ orderId, pieces }) => ({ orderId, pieces })) }));

/** Moves an order's pieces to a line. An order already on that line is joined, because a line sews an order in one go. */
export function moveJob(queues: Queue[], orderId: number, from: number | null, to: number | null, at: number, pieces: number): Queue[] {
  const taken = queues.map((q) => (q.lineId === from ? { ...q, jobs: q.jobs.filter((j) => j.orderId !== orderId) } : q));
  if (to === null || pieces < 1) return taken;
  return taken.map((q) => {
    if (q.lineId !== to) return q;
    const known = q.jobs.find((j) => j.orderId === orderId);
    if (known) return { ...q, jobs: q.jobs.map((j) => (j === known ? { orderId, pieces: j.pieces + pieces } : j)) };
    const jobs = [...q.jobs];
    jobs.splice(Math.max(0, Math.min(at, jobs.length)), 0, { orderId, pieces });
    return { ...q, jobs };
  });
}

export function Planning() {
  const w = useWords();
  const canPlan = useCan();
  const saved = useApi<Board>('/planning', ['orders']);
  const [draft, setDraft] = useState<{ queues: Queue[]; board: Board } | null>(null);
  const [editing, setEditing] = useState<Place | null>(null);
  const { busy, run, note, clear } = useAction();
  const board = draft?.board ?? saved.data;
  const change = (queues: Queue[]) => run(async () => { const next = await call<Board>('POST', '/planning/preview', queues); setDraft({ queues, board: next }); });
  const queues = draft?.queues ?? (saved.data ? queuesOf(saved.data) : []);
  const move = (place: Place, to: number | null, at: number, pieces?: number) => {
    const order = board!.orders.find((o) => o.id === place.orderId)!;
    const here = queues.find((q) => q.lineId === place.line)?.jobs.find((j) => j.orderId === place.orderId);
    void change(moveJob(queues, place.orderId, place.line, to, at, pieces ?? here?.pieces ?? order.pieces - order.planned));
  };
  useEffect(() => {
    if (!draft) return;
    const warn = (e: BeforeUnloadEvent) => e.preventDefault();
    window.addEventListener('beforeunload', warn);
    return () => window.removeEventListener('beforeunload', warn);
  }, [draft]);

  return <><Head title={w.t('plan.title')} lead={w.t(canPlan ? 'plan.lead' : 'plan.leadRead')} />
    <Loaded from={{ ...saved, data: board }}>{(b) => <>
      {draft && <div className="draft"><CircleAlert /><b>{w.t('plan.unsaved')}</b><span className="gap" /><button className="btn" disabled={busy} onClick={() => { setDraft(null); clear(); }}><Undo2 />{w.t('plan.discard')}</button>
        <button className="btn main" disabled={busy} onClick={() => run(async () => { saved.set(await call<Board>('PUT', '/planning', draft.queues)); setDraft(null); return w.t('plan.saved'); })}><Save />{w.t('plan.save')}</button></div>}
      {note}
      <Timeline board={b} canPlan={canPlan} onOpen={setEditing} onMove={move} />
      <section className="card"><h2>{w.t('plan.outcome')}</h2><div className="scroll framed"><table><thead><tr><th>{w.t('orders.order')}</th><th>{w.t('orders.ship')}</th><th>{w.t('orders.ready')}</th><th>{w.t('dash.status')}</th></tr></thead><tbody>
        {b.orders.map((o) => { const was = saved.data?.orders.find((x) => x.id === o.id)?.readyOn; return <tr key={o.id}><td><Link to={`/orders/${o.id}`}><b>{o.number}</b></Link><small>{o.buyer}, {w.text(o.style)}</small></td><td>{w.day(o.shipOn)}</td>
          <td>{o.readyOn ? w.day(o.readyOn) : '–'}{draft && was !== o.readyOn && <small className="moved">{w.t('plan.before', { date: was ? w.day(was) : '–' })}</small>}</td>
          <td>{o.planned < o.pieces ? <span className="warn">{w.t('plan.partly', { n: o.pieces - o.planned })}</span> : <RiskTag risk={o.risk} />}</td></tr>; })}</tbody></table></div></section>
      {editing && <Edit board={b} place={editing} queues={queues} onClose={() => setEditing(null)} onMove={(to, at, pieces) => { setEditing(null); move(editing, to, at, pieces); }} />}
    </>}</Loaded></>;
}

function Timeline({ board: b, canPlan, onOpen, onMove }: { board: Board; canPlan: boolean; onOpen: (p: Place) => void; onMove: (p: Place, to: number | null, at: number) => void }) {
  const w = useWords();
  const box = useRef<HTMLDivElement>(null);
  const [drag, setDrag] = useState<(Place & { x: number; y: number; moved: boolean; over: number | null; at: number }) | null>(null);
  const order = (id: number) => b.orders.find((o) => o.id === id)!;
  const end = b.lines.flatMap((l) => l.jobs.map((j) => (j.end ? daysBetween(b.today, j.end) : 0)));
  const span = Math.min(120, Math.max(20, ...end.map((d) => d + 3)));
  const waiting = b.orders.filter((o) => o.planned < o.pieces);
  const off = new Set(b.daysOff);

  const press = (e: Press, place: Place, locked: boolean) => { if (canPlan && !locked && e.button === 0) setDrag({ ...place, x: e.clientX, y: e.clientY, moved: false, over: null, at: 0 }); };
  const live = useRef(drag);
  useLayoutEffect(() => { live.current = drag; });
  const dragging = drag !== null;
  useEffect(() => {
    if (!dragging) return;
    const start = live.current!;
    const target = (x: number, y: number) => {
      const row = document.elementsFromPoint(x, y).map((el) => el.closest<HTMLElement>('[data-line]')).find(Boolean);
      if (!row) return { over: null, at: 0 };
      const blocks = [...row.querySelectorAll<HTMLElement>('[data-order]')].filter((el) => !(start.line === Number(row.dataset.line) && Number(el.dataset.order) === start.orderId));
      const before = blocks.filter((el) => { const r = el.getBoundingClientRect(); return r.left + r.width / 2 < x; }).length;
      // The order being sewn always stays in front.
      return { over: Number(row.dataset.line), at: Math.max(before, blocks.some((el) => el.dataset.running) ? 1 : 0) };
    };
    const move = (e: PointerEvent) => setDrag((d) => d && { ...d, x: e.clientX, y: e.clientY, moved: d.moved || Math.hypot(e.clientX - start.x, e.clientY - start.y) > 6, ...target(e.clientX, e.clientY) });
    const drop = (e: PointerEvent) => {
      const d = live.current!;
      setDrag(null);
      const { over, at } = target(e.clientX, e.clientY);
      if (d.moved && over !== null) onMove({ orderId: d.orderId, line: d.line }, over, at);
      else if (d.moved && d.line !== null && document.elementFromPoint(e.clientX, e.clientY)?.closest('.waiting-jobs')) onMove({ orderId: d.orderId, line: d.line }, null, 0);
    };
    const stop = () => setDrag(null);
    const key = (e: KeyboardEvent) => { if (e.key === 'Escape') stop(); };
    window.addEventListener('pointermove', move); window.addEventListener('pointerup', drop); window.addEventListener('pointercancel', stop); window.addEventListener('keydown', key);
    return () => { window.removeEventListener('pointermove', move); window.removeEventListener('pointerup', drop); window.removeEventListener('pointercancel', stop); window.removeEventListener('keydown', key); };
    // Listens once for each drag: positions are read from the ref.
  }, [dragging, onMove]);
  const wasDragged = useRef(false);
  useEffect(() => { if (drag?.moved) wasDragged.current = true; }, [drag?.moved]);
  const click = (p: Place) => { if (wasDragged.current) { wasDragged.current = false; return; } onOpen(p); };

  return <section className="card plan">
    <div className="plan-scroll" ref={box}><div className="plan-grid" style={{ '--days': span } as CSSProperties}>
      <div className="plan-days" aria-hidden="true"><span />{Array.from({ length: span }, (_, i) => addDays(b.today, i)).map((day, i) => <span key={day} className={off.has(day) ? 'off' : ''}>{i === 0 ? w.t('plan.today') : i % 3 === 0 ? w.day(day) : ''}</span>)}</div>
      {b.lines.map((l) => <div key={l.id} className={`plan-row ${drag?.moved && drag.over === l.id ? 'over' : ''}`} data-line={l.id}>
        <div className="plan-line"><b>{w.text(l.name)}</b><small>{l.people > 0 ? w.t('plan.people', { n: l.people }) : w.t('plan.noPeople')}</small></div>
        <div className="plan-track">
          {b.daysOff.filter((d) => daysBetween(b.today, d) < span).map((d) => <i key={d} className="day-off" title={w.t('plan.dayOff')} style={{ '--at': daysBetween(b.today, d) } as CSSProperties} />)}
          {l.jobs.length === 0 && <span className="soft plan-none">{w.t('plan.empty')}</span>}
          {l.jobs.filter((j) => j.left > 0).map((j, i) => { const o = order(j.orderId); const at = j.start ? daysBetween(b.today, j.start) : i * 4; const length = j.start && j.end ? daysBetween(j.start, j.end) + 1 : 4;
            return <button key={j.orderId} data-order={j.orderId} data-running={j.running || undefined} className={`job ${o.risk ?? ''} ${drag?.moved && drag.orderId === j.orderId && drag.line === l.id ? 'lifted' : ''}`} style={{ '--at': at, '--length': length, '--swatch': o.swatch } as CSSProperties}
              onPointerDown={(e) => press(e, { orderId: j.orderId, line: l.id }, j.running)} onClick={() => canPlan && click({ orderId: j.orderId, line: l.id })} aria-disabled={!canPlan}
              aria-label={w.t('plan.job', { number: o.number, n: j.pieces, from: j.start ? w.day(j.start) : '–', to: j.end ? w.day(j.end) : '–' })} title={w.t('plan.job', { number: o.number, n: j.pieces, from: j.start ? w.day(j.start) : '–', to: j.end ? w.day(j.end) : '–' })}>
              {canPlan && !j.running && <GripVertical />}<span><b>{o.number}</b><small>{j.running ? w.t('plan.running') : w.t('cut.pieces', { n: j.pieces })}</small></span></button>; })}
        </div></div>)}
    </div></div>
    <div className="waiting-jobs"><h3>{w.t('plan.unplanned')}</h3>{waiting.length === 0 ? <p className="soft">{w.t('plan.allPlanned')}</p> : <div className="chips">{waiting.map((o) => <button key={o.id} className="job chip" style={{ '--swatch': o.swatch } as CSSProperties} aria-disabled={!canPlan}
      onPointerDown={(e) => press(e, { orderId: o.id, line: null }, false)} onClick={() => canPlan && click({ orderId: o.id, line: null })}>{canPlan && <GripVertical />}<span><b>{o.number}</b><small>{w.t('cut.pieces', { n: o.pieces - o.planned })}</small></span></button>)}</div>}</div>
    {drag?.moved && <div className="job ghost" aria-hidden="true" style={{ left: drag.x, top: drag.y, '--swatch': order(drag.orderId).swatch } as CSSProperties}><span><b>{order(drag.orderId).number}</b></span></div>}
  </section>;
}

/** The same moves without a mouse. */
function Edit({ board: b, place, queues, onClose, onMove }: { board: Board; place: Place; queues: Queue[]; onClose: () => void; onMove: (to: number | null, at: number, pieces: number) => void }) {
  const w = useWords();
  const o = b.orders.find((x) => x.id === place.orderId)!;
  const here = b.lines.find((l) => l.id === place.line)?.jobs.find((j) => j.orderId === place.orderId);
  const free = o.pieces - o.planned;
  const most = (here?.pieces ?? 0) + free;
  const [line, setLine] = useState(place.line ?? b.lines[0]?.id ?? 0);
  const [pieces, setPieces] = useState(here?.pieces ?? free);
  const others = (id: number) => queues.find((q) => q.lineId === id)?.jobs.filter((j) => j.orderId !== place.orderId) ?? [];
  const now = queues.find((q) => q.lineId === place.line)?.jobs.findIndex((j) => j.orderId === place.orderId) ?? 0;
  const [at, setAt] = useState(place.line === null ? others(line).length : now);
  const firstFree = b.lines.find((l) => l.id === line)?.jobs.some((j) => j.running && j.orderId !== place.orderId) ? 1 : 0;
  const places = Array.from({ length: others(line).length + 1 }, (_, i) => i).filter((i) => i >= firstFree);
  return <Dialog title={w.t('plan.edit', { number: o.number })} onClose={onClose}><form onSubmit={submit(() => onMove(line, places.includes(at) ? at : places.at(-1)!, Math.min(pieces || 0, most)))}>
    <Field label={w.t('plan.line')}><select value={line} disabled={here?.running} onChange={(e) => { const id = Number(e.target.value); setLine(id); setAt(others(id).length); }}>{b.lines.map((l) => <option key={l.id} value={l.id}>{w.text(l.name)}</option>)}</select></Field>
    <Field label={w.t('plan.place')}><select value={places.includes(at) ? at : places.at(-1)} disabled={here?.running} onChange={(e) => setAt(Number(e.target.value))}>{(here?.running ? [0] : places).map((i) => <option key={i} value={i}>{w.n(i + 1)}</option>)}</select></Field>
    <Field label={w.t('plan.pieces')} hint={`${w.t('order.upTo', { n: most })}. ${w.t('plan.piecesHint')}`}><NumberInput min={Math.max(1, here?.sewn ?? 1)} max={most} value={pieces} onChange={setPieces} /></Field>
    <div className="between">{here && !here.running ? <button type="button" className="btn danger" onClick={() => onMove(null, 0, 0)}>{w.t('plan.remove')}</button> : <span />}<div className="actions"><button type="button" className="btn quiet" onClick={onClose}>{w.t('common.cancel')}</button><button className="btn main">{w.t('plan.apply')}<ArrowRight /></button></div></div>
  </form></Dialog>;
}
