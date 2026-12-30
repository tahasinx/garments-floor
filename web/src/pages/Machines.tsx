import { CircleAlert, CircleCheck, CircleX, Clock, Plus, TriangleAlert, Wrench } from 'lucide-react';
import { useState } from 'react';
import { call, useApi, type LineRow, type Machine, type Machines as Data } from '../api';
import type { Key } from '../messages';
import { Dialog, Field, Figure, Head, Loaded, NumberInput, submit, Tag, useAction, useCan, useWords } from '../ui';

export const machineKinds = ['lockstitch', 'overlock', 'flatlock', 'buttonhole', 'bartack'];
const looks = { good: ['good', CircleCheck], dueSoon: ['warn', Clock], overdue: ['bad', CircleAlert], failing: ['bad', TriangleAlert] } as const;

export function Machines() {
  const w = useWords();
  const canService = useCan('supervisor');
  const canEdit = useCan();
  const page = useApi<Data>('/machines', ['machines']);
  const [servicing, setServicing] = useState<Machine | null>(null);
  const [editing, setEditing] = useState<Machine | 'new' | null>(null);
  return <><Head title={w.t('machines.title')} lead={w.t('machines.lead')}>{canEdit && <button className="btn main" onClick={() => setEditing('new')}><Plus />{w.t('machines.add')}</button>}</Head>
    <Loaded from={page}>{(d) => <>
      <dl className="figures"><Figure label={w.t('machines.due')} value={w.n(d.due)} tone={d.due > 0 ? 'bad' : undefined} /><Figure label={w.t('machines.lost')} value={w.n(d.lostMinutes)} /><Figure label={w.t('machines.all')} value={w.n(d.machines.filter((m) => m.active).length)} /></dl>
      <section className="card">{d.machines.length === 0 ? <p className="empty">{w.t('machines.none')}</p> : <div className="scroll framed"><table><thead><tr><th>{w.t('balance.machine')}</th><th>{w.t('bundle.line')}</th><th>{w.t('machines.state')}</th><th>{w.t('machines.next')}</th><th>{w.t('machines.breakdowns')}</th><th /></tr></thead>
        <tbody>{d.machines.map((m) => { const [tone, icon] = looks[m.state]; return <tr key={m.id} className={m.active ? '' : 'faded'}><td><b>{m.code}</b><small>{w.t(`machine.${m.kind}` as Key)}</small></td><td>{w.text(m.line)}</td>
          <td>{m.active ? <Tag tone={tone} icon={icon}>{w.t(`machines.${m.state}`)}</Tag> : <Tag tone="plain" icon={CircleX}>{w.t('machines.retired')}</Tag>}</td><td>{w.day(m.serviceOn)}</td>
          <td>{m.breakdowns > 0 ? <>{w.t('machines.breakdownsText', { n: m.breakdowns, m: m.lostMinutes })}{m.daysBetween !== null && <small>{w.t('machines.between', { n: m.daysBetween })}</small>}</> : '–'}</td>
          <td className="end">{canService && m.active && <button className="btn" onClick={() => setServicing(m)}><Wrench />{w.t('machines.service')}</button>}{canEdit && <button className="btn quiet" onClick={() => setEditing(m)}>{w.t('set.edit')}</button>}</td></tr>; })}</tbody></table></div>}</section>
    </>}</Loaded>
    {servicing && <Service machine={servicing} onClose={() => setServicing(null)} onDone={() => { setServicing(null); void page.reload(); }} />}
    {editing && <Edit machine={editing === 'new' ? null : editing} onClose={() => setEditing(null)} onDone={() => { setEditing(null); void page.reload(); }} />}
  </>;
}

function Service({ machine: m, onClose, onDone }: { machine: Machine; onClose: () => void; onDone: () => void }) {
  const w = useWords();
  const [text, setText] = useState('');
  const { busy, run, note } = useAction();
  return <Dialog title={`${w.t('machines.service')}, ${m.code}`} onClose={onClose}><form onSubmit={submit(() => run(async () => { await call('POST', `/machines/${m.id}/service`, { note: text }); onDone(); }))}>
    <Field label={w.t('machines.note')}><textarea required maxLength={300} rows={3} value={text} onChange={(e) => setText(e.target.value)} /></Field>{note}
    <div className="between"><button type="button" className="btn quiet" onClick={onClose}>{w.t('common.cancel')}</button><button className="btn main" disabled={busy}><Wrench />{w.t('machines.service')}</button></div></form>
    <h3>{w.t('machines.history')}</h3>{m.history.length === 0 ? <p className="soft">{w.t('machines.noHistory')}</p> : <ul className="rows">{m.history.map((h, i) => <li key={i}><div><b>{h.note}</b><small>{w.day(h.day)}, {h.by}</small></div></li>)}</ul>}
  </Dialog>;
}

function Edit({ machine: m, onClose, onDone }: { machine: Machine | null; onClose: () => void; onDone: () => void }) {
  const w = useWords();
  const lines = useApi<LineRow[]>('/admin/lines');
  const [form, setForm] = useState({ code: m?.code ?? '', kind: m?.kind ?? 'lockstitch', lineId: m?.lineId ?? 0, serviceEveryDays: m?.serviceEveryDays ?? 45, active: m?.active ?? true });
  const { busy, run, note } = useAction();
  return <Dialog title={m?.code ?? w.t('machines.add')} onClose={onClose}><Loaded from={lines}>{(list) => <form onSubmit={submit(() => run(async () => { await call(m ? 'PUT' : 'POST', m ? `/machines/${m.id}` : '/machines', { ...form, lineId: form.lineId || list[0]?.id || 0, serviceEveryDays: form.serviceEveryDays || 0 }); onDone(); }))}>
    {!m && <Field label={w.t('machines.code')}><input required value={form.code} onChange={(e) => setForm({ ...form, code: e.target.value })} /></Field>}
    <div className="pair"><Field label={w.t('machines.kind')}><select value={form.kind} onChange={(e) => setForm({ ...form, kind: e.target.value })}>{machineKinds.map((k) => <option key={k} value={k}>{w.t(`machine.${k}` as Key)}</option>)}</select></Field>
      <Field label={w.t('bundle.line')}><select value={form.lineId || list[0]?.id} onChange={(e) => setForm({ ...form, lineId: Number(e.target.value) })}>{list.map((l) => <option key={l.id} value={l.id}>{w.text(l.name)}</option>)}</select></Field></div>
    <Field label={w.t('machines.every')}><NumberInput min={1} max={730} value={form.serviceEveryDays} onChange={(v) => setForm({ ...form, serviceEveryDays: v })} /></Field>
    {m && <label className="tick"><input type="checkbox" checked={form.active} onChange={(e) => setForm({ ...form, active: e.target.checked })} />{w.t('set.active')}</label>}{note}
    <div className="between"><button type="button" className="btn quiet" onClick={onClose}>{w.t('common.cancel')}</button><button className="btn main" disabled={busy}>{w.t('order.save')}</button></div></form>}</Loaded></Dialog>;
}
