import { useEffect, useState } from 'react';
import { call, useApi, type Audit } from '../api';
import { messages, type Key } from '../messages';
import { Field, Head, Loaded, useAction, useWords } from '../ui';

const areas = ['order', 'line', 'plan', 'quality', 'machine', 'operator', 'style', 'user', 'alert', 'factory'];

/** The server stores codes and values. Known codes inside the values are put into words too. */
export function describe(w: ReturnType<typeof useWords>, a: Audit['rows'][number]) {
  const word = (prefix: string, v: string) => (`${prefix}.${v}` in messages ? w.t(`${prefix}.${v}` as Key) : v);
  const [area] = a.action.split('.');
  const values = a.values.map((v, i) => {
    if (a.action === 'line.stop') return i === 0 ? [word('stop', v), a.values[1]].filter(Boolean).join(', ') : v;
    if (area === 'quality') return word('defect', /^\d+$/.test(v) ? w.n(Number(v)) : v);
    if (a.action === 'machine.add') return word('machine', v);
    if (a.action === 'user.add') return word('role', v.toLowerCase());
    if (/^\d{4}-\d\d-\d\d$/.test(v)) return w.day(v);
    return /^\d{1,9}$/.test(v) ? w.n(Number(v)) : v;
  });
  const subject = a.action === 'alert.rule' ? word('rule', a.subject) : a.subject;
  return w.t(`audit.${a.action}` as Key, { s: subject, ...Object.fromEntries(values.map((v, i) => [i, v])) });
}

export function Activity() {
  const w = useWords();
  const [by, setBy] = useState('');
  const [area, setArea] = useState('');
  const path = `/admin/audit?by=${encodeURIComponent(by)}&area=${area}`;
  const page = useApi<Audit>(path, ['line', 'orders', 'quality', 'machines', 'alerts']);
  const [more, setMore] = useState<Audit['rows']>([]);
  const [older, setOlder] = useState<number | null>(null);
  const { busy, run, note } = useAction();
  useEffect(() => { setMore([]); setOlder(null); }, [path]);
  return <><Head title={w.t('audit.title')} lead={w.t('audit.lead')} />
    <Loaded from={page}>{(d) => { const next = more.length > 0 ? older : d.older; const rows = [...new Map([...d.rows, ...more].map((r) => [r.id, r])).values()]; return <section className="card">
      <div className="grid filters"><Field label={w.t('audit.by')}><select value={by} onChange={(e) => setBy(e.target.value)}><option value="">{w.t('audit.anyone')}</option>{d.people.map((p) => <option key={p}>{p}</option>)}</select></Field>
        <Field label={w.t('audit.area')}><select value={area} onChange={(e) => setArea(e.target.value)}><option value="">{w.t('audit.anything')}</option>{areas.map((a) => <option key={a} value={a}>{w.t(`area.${a}` as Key)}</option>)}</select></Field></div>
      {rows.length === 0 ? <p className="empty">{w.t('audit.none')}</p> : <div className="scroll framed"><table className="wrap-text"><thead><tr><th>{w.t('audit.when')}</th><th>{w.t('audit.by')}</th><th>{w.t('audit.area')}</th></tr></thead><tbody>{rows.map((r) => <tr key={r.id}><td>{w.moment(r.at)}</td><td>{r.by}</td><td>{describe(w, r)}</td></tr>)}</tbody></table></div>}
      {next && <button className="btn" disabled={busy} onClick={() => run(async () => { const x = await call<Audit>('GET', `${path}&before=${next}`); setMore([...more, ...x.rows]); setOlder(x.older); })}>{w.t('audit.older')}</button>}{note}
    </section>; }}</Loaded></>;
}
