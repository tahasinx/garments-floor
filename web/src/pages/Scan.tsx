import { Camera as CameraIcon, CircleAlert, CircleCheck, CloudOff, CloudUpload, ScanLine, Send, Trash2 } from 'lucide-react';
import { useCallback, useEffect, useRef, useState } from 'react';
import { Link, useNavigate, useParams } from 'react-router';
import { ApiError, call, useApi, useOnline, type Bundle, type Floor } from '../api';
import { Camera } from '../Camera';
import { forgetScan, saveScan, sendScans, storedBundle, storeLine, useScans, useStored } from '../offline';
import { Field, Head, Loaded, NumberInput, submit, useAction, useCan, useMe, useWords } from '../ui';

/** The bundle from the server, or the copy on this device when the server cannot be reached. */
function useBundle(code: string | undefined) {
  const online = useOnline();
  const [state, setState] = useState<{ code?: string; data?: Bundle; error?: ApiError }>({});
  const load = useCallback(async () => {
    if (!code) return;
    try { setState({ code, data: await call<Bundle>('GET', `/bundles/${encodeURIComponent(code)}`) }); }
    catch (e) {
      if (!(e instanceof ApiError) || e.code !== 'network') return setState({ code, error: e as ApiError });
      try { setState({ code, data: await storedBundle(code) }); } catch (inner) { setState({ code, error: inner instanceof ApiError ? inner : new ApiError('network') }); }
    }
  }, [code]);
  useEffect(() => { void load(); }, [load, online]);
  const now = state.code === code ? state : {};
  return { data: now.data, error: now.error, reload: load, set: (data: Bundle) => setState({ code, data }) };
}

export function Scan() {
  const w = useWords();
  const { code } = useParams();
  const go = useNavigate();
  const canScan = useCan('supervisor');
  const [typed, setTyped] = useState('');
  const [camera, setCamera] = useState(false);
  const box = useRef<HTMLInputElement>(null);
  useEffect(() => box.current?.focus(), []);
  const bundle = useBundle(code?.toUpperCase());
  const find = (text: string) => { if (text.trim()) { void go(`/scan/${encodeURIComponent(text.trim().toUpperCase())}`); setTyped(''); } };
  return <>
    <Head title={w.t('scan.title')} />
    {/* A handheld scanner types the code and presses Enter, so a plain form is all it needs. */}
    <form className="scanbox" onSubmit={submit(() => find(typed))}>
      <Field label={w.t('scan.code')} hint={w.t('scan.codeHint')}><input ref={box} value={typed} onChange={(e) => setTyped(e.target.value)} autoComplete="off" autoCapitalize="characters" spellCheck={false} /></Field>
      <button className="btn main"><ScanLine />{w.t('scan.find')}</button>
      {'mediaDevices' in navigator && <button type="button" className="btn" onClick={() => setCamera(true)}><CameraIcon />{w.t('scan.camera')}</button>}
    </form>
    {camera && <Camera onClose={() => setCamera(false)} onCode={(c) => { setCamera(false); find(c); }} />}
    {canScan && <Unsent />}
    {code ? <Loaded from={bundle}>{(b) => <Opened key={b.code} bundle={b} onChange={bundle.set} onDone={() => box.current?.focus()} />}</Loaded> : <p className="empty">{w.t('scan.empty')}</p>}
    {canScan && <OfflineCard />}
  </>;
}

function Opened({ bundle: b, onChange, onDone }: { bundle: Bundle; onChange: (b: Bundle) => void; onDone: () => void }) {
  const w = useWords();
  const me = useMe();
  const canScan = useCan('supervisor');
  const [operator, setOperator] = useState('');
  const [picked, setPicked] = useState<number | null>(null);
  const waiting = b.steps.filter((s) => s.waiting > 0);
  const step = waiting.find((s) => s.sequence === picked) ?? waiting[0];
  const [counts, setCounts] = useState<{ good: number; rejected: number } | null>(null);
  const good = counts?.good ?? step?.waiting ?? 0;
  const rejected = counts?.rejected ?? 0;
  const { busy, run, note } = useAction();
  const save = () => run(async () => {
    const done = await saveScan(b, { operatorCode: operator, sequence: step!.sequence, good: good || 0, rejected: rejected || 0 }, me);
    onChange(done.bundle);
    setCounts(null); setPicked(null); setOperator(''); onDone();
    return w.t(done.kept ? 'offline.kept' : 'scan.saved', { n: good || 0 });
  });
  return <div className="split wide-left">
    <section className="card"><div className="ticket-head"><i className="swatch" style={{ background: b.swatch }} /><div><h2>{b.code}</h2><p>{w.text(b.style)}, {b.orderNumber}</p></div></div>
      <dl className="facts">{([['bundle.colour', w.text(b.colour)], ['bundle.size', b.size], ['bundle.shade', b.shade], ['bundle.roll', b.roll], ['line.pieces', w.n(b.pieces)], ['bundle.line', b.line ? w.text(b.line) : w.t('scan.notStarted')]] as const).map(([k, v]) => <div key={k}><dt>{w.t(k)}</dt><dd>{v}</dd></div>)}</dl>
      <h3>{w.t('scan.route')}</h3>
      <ol className="route">{b.steps.map((s) => <li key={s.sequence} className={s.waiting > 0 ? 'here' : s.good > 0 ? 'past' : ''}><span className="knot" /><div><b>{w.text(s.name)}</b><small>{s.by.map(w.text).join(', ')}</small></div>
        <span>{s.waiting > 0 ? w.t('line.waiting', { n: s.waiting }) : s.good > 0 ? w.n(s.good) : ''}{s.rejected > 0 && <em>{w.t('order.rejected', { n: s.rejected })}</em>}</span></li>)}</ol>
    </section>
    <section className="card">{b.complete ? <><p className="note good"><CircleCheck />{w.t('scan.complete')}</p>{note}</> : !canScan ? <p className="soft">{w.t('scan.readOnly')}</p> : step && <form onSubmit={submit(save)}>
      <Field label={w.t('scan.step')}><select value={step.sequence} onChange={(e) => { setPicked(Number(e.target.value)); setCounts(null); }}>{waiting.map((s) => <option key={s.sequence} value={s.sequence}>{w.text(s.name)} ({w.t('line.waiting', { n: s.waiting })})</option>)}</select></Field>
      <Field label={w.t('scan.operator')} hint={w.t('scan.operatorHint')}><input required value={operator} onChange={(e) => setOperator(e.target.value)} autoComplete="off" /></Field>
      <div className="pair"><Field label={w.t('scan.good')}><NumberInput value={good} onChange={(v) => setCounts({ good: v, rejected })} /></Field><Field label={w.t('scan.rejected')}><NumberInput value={rejected} onChange={(v) => setCounts({ good, rejected: v })} /></Field></div>
      <button className="btn main" disabled={busy}>{w.t('scan.save')}</button>{note}
    </form>}</section>
  </div>;
}

/** Scans that have not reached the server, and the ones it handed back. */
function Unsent() {
  const w = useWords();
  const me = useMe();
  const online = useOnline();
  const scans = useScans();
  const { busy, run, note } = useAction();
  const mine = scans.filter((s) => s.by === me.email);
  const waiting = mine.filter((s) => !s.error);
  const refused = mine.filter((s) => s.error);
  const others = [...new Map(scans.filter((s) => s.by !== me.email).map((s) => [s.by, s.byName]))];
  if (scans.length === 0 && online) return note;
  return <section className="card unsent">
    {!online && <p className="note warn"><CloudOff />{w.t('offline.now')}</p>}
    {waiting.length > 0 && <div className="between"><b className="with-icon"><CloudUpload />{w.t('offline.waiting', { n: waiting.length })}</b><button className="btn" disabled={busy} onClick={() => run(() => sendScans(me.email))}><Send />{w.t('offline.send')}</button></div>}
    {others.map(([by, name]) => <p key={by} className="soft">{w.t('offline.others', { n: scans.filter((s) => s.by === by).length, name })}</p>)}
    {refused.length > 0 && <><h3 className="with-icon bad"><CircleAlert />{w.t('offline.refused')}</h3><p className="soft">{w.t('offline.refusedHint')}</p><ul className="rows">{refused.map((s) => <li key={s.id}><div><b><Link to={`/scan/${s.code}`}>{w.t('offline.scan', { code: s.code, n: s.good, who: s.operatorCode })}</Link></b><small>{w.moment(new Date(s.at).toISOString())}. {w.error(new ApiError(s.error!, s.values))}</small></div>
      <button className="btn quiet square" aria-label={w.t('cut.remove')} title={w.t('cut.remove')} onClick={() => void forgetScan(s.id)}><Trash2 /></button></li>)}</ul></>}{note}
  </section>;
}

/** Chooses the line whose bundles stay on this device, and keeps that copy fresh while this page is open. */
function OfflineCard() {
  const w = useWords();
  const online = useOnline();
  const floor = useApi<Floor>('/floor');
  const stored = useStored();
  const { busy, run, note } = useAction();
  const lineId = stored?.lineId;
  useEffect(() => {
    if (!online || lineId === undefined) return;
    const fresh = () => void storeLine(lineId).catch(() => undefined);
    fresh();
    const timer = setInterval(fresh, 60_000);
    return () => clearInterval(timer);
  }, [online, lineId]);
  return <section className="card"><h2>{w.t('offline.title')}</h2><p className="soft">{stored ? w.t('offline.ready', { n: stored.count, time: w.time(new Date(stored.at).toISOString()) }) : w.t('offline.notReady')}</p>
    {floor.data && <Field label={w.t('offline.line')}><select disabled={busy || !online} value={lineId ?? ''} onChange={(e) => run(() => storeLine(Number(e.target.value)))}><option value="" disabled>–</option>{floor.data.lines.map((l) => <option key={l.id} value={l.id}>{w.text(l.name)}</option>)}</select></Field>}{note}
  </section>;
}
