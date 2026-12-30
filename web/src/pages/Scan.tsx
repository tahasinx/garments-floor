import { CircleCheck, ScanLine } from 'lucide-react';
import { useEffect, useRef, useState } from 'react';
import { useNavigate, useParams } from 'react-router';
import { call, useApi, type Bundle } from '../api';
import { Field, Head, Loaded, NumberInput, submit, useAction, useCan, useWords } from '../ui';

export function Scan() {
  const w = useWords();
  const { code } = useParams();
  const go = useNavigate();
  const [typed, setTyped] = useState('');
  const box = useRef<HTMLInputElement>(null);
  useEffect(() => box.current?.focus(), []);
  const bundle = useApi<Bundle>(code ? `/bundles/${encodeURIComponent(code)}` : null, ['line']);
  return <>
    <Head title={w.t('scan.title')} />
    {/* A handheld scanner types the code and presses Enter, so a plain form is all it needs. */}
    <form className="scanbox" onSubmit={submit(() => { if (typed.trim()) { go(`/scan/${encodeURIComponent(typed.trim().toUpperCase())}`); setTyped(''); } })}>
      <Field label={w.t('scan.code')} hint={w.t('scan.codeHint')}><input ref={box} value={typed} onChange={(e) => setTyped(e.target.value)} autoComplete="off" autoCapitalize="characters" spellCheck={false} /></Field>
      <button className="btn main"><ScanLine />{w.t('scan.find')}</button>
    </form>
    {code ? <Loaded from={bundle}>{(b) => <Opened key={b.code} bundle={b} onChange={bundle.set} onDone={() => box.current?.focus()} />}</Loaded> : <p className="empty">{w.t('scan.empty')}</p>}
  </>;
}

function Opened({ bundle: b, onChange, onDone }: { bundle: Bundle; onChange: (b: Bundle) => void; onDone: () => void }) {
  const w = useWords();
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
    onChange(await call<Bundle>('POST', `/bundles/${b.code}/scans`, { operatorCode: operator, sequence: step!.sequence, good: good || 0, rejected: rejected || 0 }));
    setCounts(null); setPicked(null); setOperator(''); onDone();
    return w.t('scan.saved', { n: good || 0 });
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
