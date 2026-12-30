import { ArrowUp, Plus, Trash2 } from 'lucide-react';
import { useState, type ReactNode } from 'react';
import { NavLink, useParams } from 'react-router';
import { call, useApi, type FactoryRow, type LineRow, type OperatorRow, type Order, type Role, type Style, type StyleStep, type Text, type UserRow } from '../api';
import type { Key } from '../messages';
import { Dialog, Field, Head, Loaded, NumberInput, submit, useAction, useWords } from '../ui';
import { machineKinds } from './Machines';

const tabs = [['operators', 'set.people'], ['lines', 'set.lines'], ['styles', 'set.styles'], ['users', 'set.users'], ['factory', 'set.factory']] as const;
const kinds = [...machineKinds, 'manual'];
const blank: Text = { en: '', bn: '' };

export function Settings() {
  const w = useWords();
  const { tab = 'operators' } = useParams();
  return <><Head title={w.t('set.title')} /><nav className="tabs links" aria-label={w.t('set.title')}>{tabs.map(([to, label]) => <NavLink key={to} to={`/settings/${to}`} className={() => (tab === to ? 'on' : '')} aria-current={tab === to ? 'page' : undefined}>{w.t(label)}</NavLink>)}</nav>
    {tab === 'operators' ? <Operators /> : tab === 'lines' ? <Lines /> : tab === 'styles' ? <Styles /> : tab === 'users' ? <Users /> : <Factory />}</>;
}

function Names({ value, onChange }: { value: Text; onChange: (t: Text) => void }) {
  const w = useWords();
  return <div className="pair"><Field label={w.t('set.nameEn')}><input required maxLength={100} value={value.en} onChange={(e) => onChange({ ...value, en: e.target.value })} /></Field><Field label={w.t('set.nameBn')}><input maxLength={100} lang="bn" value={value.bn} onChange={(e) => onChange({ ...value, bn: e.target.value })} /></Field></div>;
}
function List<T extends { id: number }>({ path, head, row, edit, empty }: { path: string; head: ReactNode; row: (x: T) => ReactNode; edit: (x: T | null, done: () => void) => ReactNode; empty?: ReactNode }) {
  const w = useWords();
  const page = useApi<T[]>(path);
  const [open, setOpen] = useState<T | 'new' | null>(null);
  const done = () => { setOpen(null); void page.reload(); };
  return <section className="card"><div className="card-top"><span /><button className="btn main" onClick={() => setOpen('new')}><Plus />{w.t('set.add')}</button></div>
    <Loaded from={page}>{(list) => list.length === 0 ? <p className="empty">{empty ?? w.t('set.none')}</p> : <div className="scroll framed"><table><thead><tr>{head}<th /></tr></thead><tbody>{list.map((x) => <tr key={x.id} className={'active' in x && !x.active ? 'faded' : ''}>{row(x)}<td className="end"><button className="btn quiet" onClick={() => setOpen(x)}>{w.t('set.edit')}</button></td></tr>)}</tbody></table></div>}</Loaded>
    {open && edit(open === 'new' ? null : open, done)}</section>;
}
function Editor({ title, onClose, onSave, children, wide }: { title: string; onClose: () => void; onSave: () => Promise<unknown>; children: ReactNode; wide?: boolean }) {
  const w = useWords();
  const { busy, run, note } = useAction();
  return <Dialog title={title} onClose={onClose} wide={wide}><form onSubmit={submit(() => run(async () => { await onSave(); onClose(); }))}>{children}{note}<div className="between"><button type="button" className="btn quiet" onClick={onClose}>{w.t('common.cancel')}</button><button className="btn main" disabled={busy}>{w.t('order.save')}</button></div></form></Dialog>;
}
function Active({ value, onChange }: { value: boolean; onChange: (v: boolean) => void }) {
  const w = useWords();
  return <label className="tick"><input type="checkbox" checked={value} onChange={(e) => onChange(e.target.checked)} />{w.t('set.active')}</label>;
}

function Operators() {
  const w = useWords();
  const lines = useApi<LineRow[]>('/admin/lines');
  const line = (id: number) => { const l = lines.data?.find((x) => x.id === id); return l ? w.text(l.name) : ''; };
  return <List<OperatorRow> path="/admin/operators" head={<><th>{w.t('pay.operator')}</th><th>{w.t('bundle.line')}</th><th>{w.t('set.trained')}</th><th className="num">{w.t('set.wage')}</th></>}
    row={(o) => <><td><b>{w.text(o.name)}</b><small>{o.code}{!o.active && `, ${w.t('set.inactive')}`}</small></td><td>{line(o.lineId)}</td><td className="wrap-cell">{o.worked.map((k) => w.t(`machine.${k}` as Key)).join(', ')}</td><td className="num">{w.taka(o.monthlyWage)}</td></>}
    edit={(o, done) => <OperatorForm row={o} lines={lines.data ?? []} onClose={done} />} />;
}
function OperatorForm({ row, lines, onClose }: { row: OperatorRow | null; lines: LineRow[]; onClose: () => void }) {
  const w = useWords();
  const [f, set] = useState({ code: row?.code ?? '', name: row?.name ?? blank, lineId: row?.lineId ?? lines[0]?.id ?? 0, wage: (row?.monthlyWage ?? 1_500_000) / 100, machines: row?.machines ?? [], active: row?.active ?? true });
  return <Editor title={row ? w.text(row.name) : w.t('set.people')} onClose={onClose} onSave={() => call(row ? 'PUT' : 'POST', `/admin/operators${row ? `/${row.id}` : ''}`, { code: f.code, name: f.name, lineId: f.lineId, monthlyWage: Math.round((f.wage || 0) * 100), machines: f.machines, active: f.active })}>
    {!row && <Field label={w.t('set.card')}><input required maxLength={20} value={f.code} onChange={(e) => set({ ...f, code: e.target.value })} /></Field>}<Names value={f.name} onChange={(name) => set({ ...f, name })} />
    <div className="pair"><Field label={w.t('bundle.line')}><select value={f.lineId} onChange={(e) => set({ ...f, lineId: Number(e.target.value) })}>{lines.map((l) => <option key={l.id} value={l.id}>{w.text(l.name)}</option>)}</select></Field><Field label={w.t('set.wage')}><NumberInput step="0.01" value={f.wage} onChange={(wage) => set({ ...f, wage })} /></Field></div>
    <fieldset><legend>{w.t('set.trained')}</legend><div className="ticks">{kinds.map((k) => { const worked = row?.worked.includes(k) && !row.machines.includes(k); return <label key={k} className="tick"><input type="checkbox" disabled={worked} checked={worked || f.machines.includes(k)} onChange={(e) => set({ ...f, machines: e.target.checked ? [...f.machines, k] : f.machines.filter((x) => x !== k) })} />{w.t(`machine.${k}` as Key)}</label>; })}</div></fieldset>
    {row && <Active value={f.active} onChange={(active) => set({ ...f, active })} />}</Editor>;
}

function Lines() {
  const w = useWords();
  return <List<LineRow> path="/admin/lines" head={<><th>{w.t('bundle.line')}</th><th className="num">{w.t('set.people')}</th><th className="num">{w.t('set.target')}</th></>} row={(l) => <><td><b>{w.text(l.name)}</b></td><td className="num">{w.n(l.people)}</td><td className="num">{w.percent(l.targetEfficiency)}</td></>}
    edit={(l, done) => <LineForm row={l} onClose={done} />} />;
}
function LineForm({ row, onClose }: { row: LineRow | null; onClose: () => void }) {
  const w = useWords();
  const [name, setName] = useState(row?.name ?? blank);
  const [target, setTarget] = useState(Math.round((row?.targetEfficiency ?? 0.6) * 1000) / 10);
  return <Editor title={row ? w.text(row.name) : w.t('set.lines')} onClose={onClose} onSave={() => call(row ? 'PUT' : 'POST', `/admin/lines${row ? `/${row.id}` : ''}`, { name, targetEfficiency: (target || 0) / 100 })}><Names value={name} onChange={setName} /><Field label={w.t('set.target')}><NumberInput min={10} max={120} step="0.1" value={target} onChange={setTarget} /></Field></Editor>;
}

function Styles() {
  const w = useWords();
  return <List<Style> path="/styles" head={<><th>{w.t('new.style')}</th><th>{w.t('set.steps')}</th></>} row={(s) => <><td><b>{s.code}</b><small>{w.text(s.name)}</small></td><td>{w.t('set.stepsN', { n: s.operations.length, m: s.smv })}</td></>} edit={(s, done) => <StyleForm row={s} onClose={done} />} />;
}
function StyleForm({ row, onClose }: { row: Style | null; onClose: () => void }) {
  const w = useWords();
  const empty = (): StyleStep => ({ sequence: 0, name: blank, machine: 'lockstitch', smv: 1, paisaPerDozen: 1500 });
  const [code, setCode] = useState(row?.code ?? '');
  const [name, setName] = useState(row?.name ?? blank);
  const [steps, setSteps] = useState(row?.operations ?? [empty()]);
  const edit = (i: number, change: Partial<StyleStep>) => setSteps(steps.map((s, k) => (k === i ? { ...s, ...change } : s)));
  const fixed = row?.inUse ?? false;
  return <Editor wide title={row?.code ?? w.t('set.styles')} onClose={onClose} onSave={() => call(row ? 'PUT' : 'POST', `/styles${row ? `/${row.id}` : ''}`, { code, name, operations: steps.map((s) => ({ ...s, smv: s.smv || 0, paisaPerDozen: Math.round(s.paisaPerDozen || 0) })) })}>
    <Field label={w.t('set.code')}><input required maxLength={30} value={code} onChange={(e) => setCode(e.target.value)} /></Field><Names value={name} onChange={setName} />
    <fieldset><legend>{w.t('set.steps')}</legend>{fixed && <p className="soft">{w.t('set.stepsLocked')}</p>}<ol className="style-steps">{steps.map((s, i) => <li key={i}><b className="num">{w.n(i + 1)}</b>
      <Field label={w.t('set.nameEn')}><input required maxLength={100} value={s.name.en} onChange={(e) => edit(i, { name: { ...s.name, en: e.target.value } })} /></Field><Field label={w.t('set.nameBn')}><input maxLength={100} lang="bn" value={s.name.bn} onChange={(e) => edit(i, { name: { ...s.name, bn: e.target.value } })} /></Field>
      <Field label={w.t('balance.machine')}><select disabled={fixed} value={s.machine} onChange={(e) => edit(i, { machine: e.target.value })}>{kinds.map((k) => <option key={k} value={k}>{w.t(`machine.${k}` as Key)}</option>)}</select></Field>
      <Field label={w.t('set.smv')}><NumberInput min={0.01} step="0.01" value={s.smv} onChange={(smv) => edit(i, { smv })} /></Field><Field label={w.t('set.rate')}><NumberInput step="0.01" value={s.paisaPerDozen / 100} onChange={(v) => edit(i, { paisaPerDozen: v * 100 })} /></Field>
      <span className="step-tools"><button type="button" className="btn quiet square" disabled={fixed || i === 0} aria-label={w.t('set.up')} title={w.t('set.up')} onClick={() => setSteps(steps.map((x, k) => (k === i - 1 ? s : k === i ? steps[i - 1]! : x)))}><ArrowUp /></button><button type="button" className="btn quiet square" disabled={fixed || steps.length === 1} aria-label={w.t('cut.remove')} title={w.t('cut.remove')} onClick={() => setSteps(steps.filter((_, k) => k !== i))}><Trash2 /></button></span></li>)}</ol>
      {!fixed && <button type="button" className="btn" onClick={() => setSteps([...steps, empty()])}><Plus />{w.t('set.addStep')}</button>}</fieldset></Editor>;
}

const roles: Role[] = ['manager', 'cutting', 'supervisor', 'quality', 'accounts', 'buyer'];
function Users() {
  const w = useWords();
  const orders = useApi<Order[]>('/orders');
  const buyers = [...new Set(orders.data?.map((o) => o.buyer) ?? [])].sort();
  return <List<UserRow> path="/admin/users" head={<><th>{w.t('login.email')}</th><th>{w.t('set.role')}</th></>} row={(u) => <><td><b>{w.text(u.name)}</b><small>{u.email}{!u.active && `, ${w.t('set.inactive')}`}</small></td><td>{w.t(`role.${u.role}`)}{u.buyer && <small>{u.buyer}</small>}</td></>} edit={(u, done) => <UserForm row={u} buyers={buyers} onClose={done} />} />;
}
function UserForm({ row, buyers, onClose }: { row: UserRow | null; buyers: string[]; onClose: () => void }) {
  const w = useWords();
  const [f, set] = useState({ email: row?.email ?? '', name: row?.name ?? blank, role: row?.role ?? ('supervisor' as Role), buyer: row?.buyer ?? '', active: row?.active ?? true, password: '' });
  return <Editor title={row?.email ?? w.t('set.users')} onClose={onClose} onSave={() => call(row ? 'PUT' : 'POST', `/admin/users${row ? `/${row.id}` : ''}`, { ...f, buyer: f.role === 'buyer' ? f.buyer || buyers[0] : null, password: f.password || null })}>
    {!row && <Field label={w.t('login.email')}><input type="email" required value={f.email} onChange={(e) => set({ ...f, email: e.target.value })} /></Field>}<Names value={f.name} onChange={(name) => set({ ...f, name })} />
    <div className="pair"><Field label={w.t('set.role')}><select value={f.role} onChange={(e) => set({ ...f, role: e.target.value as Role })}>{roles.map((r) => <option key={r} value={r}>{w.t(`role.${r}`)}</option>)}</select></Field>{f.role === 'buyer' && <Field label={w.t('new.buyer')}><select value={f.buyer || buyers[0]} onChange={(e) => set({ ...f, buyer: e.target.value })}>{buyers.map((b) => <option key={b}>{b}</option>)}</select></Field>}</div>
    <Field label={w.t(row ? 'set.newPassword' : 'login.password')} hint={w.t(row ? 'set.keepPassword' : 'setup.passwordHint')}><input type="password" autoComplete="new-password" minLength={10} required={!row} value={f.password} onChange={(e) => set({ ...f, password: e.target.value })} /></Field>
    {row && <Active value={f.active} onChange={(active) => set({ ...f, active })} />}</Editor>;
}

const days = ['saturday', 'sunday', 'monday', 'tuesday', 'wednesday', 'thursday', 'friday'];
function Factory() {
  const page = useApi<FactoryRow>('/admin/settings');
  return <section className="card narrow"><Loaded from={page}>{(d) => <FactoryForm row={d} />}</Loaded></section>;
}
function FactoryForm({ row }: { row: FactoryRow }) {
  const w = useWords();
  const [f, set] = useState({ ...row, start: row.start.slice(0, 5), breakFrom: row.breakFrom.slice(0, 5), breakTo: row.breakTo.slice(0, 5), end: row.end.slice(0, 5) });
  const [day, setDay] = useState('');
  const { busy, run, note } = useAction();
  return <form onSubmit={submit(() => run(async () => { await call('PUT', '/admin/settings', { ...f, start: `${f.start}:00`, breakFrom: `${f.breakFrom}:00`, breakTo: `${f.breakTo}:00`, end: `${f.end}:00` }); return w.t('set.saved'); }))}>
    <Field label={w.t('setup.factory')}><input maxLength={100} value={f.name} onChange={(e) => set({ ...f, name: e.target.value })} /></Field>
    <div className="grid small">{(['start', 'breakFrom', 'breakTo', 'end'] as const).map((k) => <Field key={k} label={w.t(`set.${k}`)}><input type="time" required value={f[k]} onChange={(e) => set({ ...f, [k]: e.target.value })} /></Field>)}</div>
    <Field label={w.t('set.weekly')}><select value={f.weeklyHoliday} onChange={(e) => set({ ...f, weeklyHoliday: e.target.value })}>{days.map((d) => <option key={d} value={d}>{w.t(`day.${d}` as Key)}</option>)}</select></Field>
    <fieldset><legend>{w.t('set.holidays')}</legend>{f.holidays.length > 0 && <ul className="rows">{f.holidays.map((h) => <li key={h}><div><b>{w.day(h)}, {h.slice(0, 4)}</b></div><button type="button" className="btn quiet square" aria-label={w.t('cut.remove')} onClick={() => set({ ...f, holidays: f.holidays.filter((x) => x !== h) })}><Trash2 /></button></li>)}</ul>}
      <div className="inline-row"><input type="date" aria-label={w.t('set.addHoliday')} value={day} onChange={(e) => setDay(e.target.value)} /><button type="button" className="btn" disabled={!day || f.holidays.includes(day)} onClick={() => { set({ ...f, holidays: [...f.holidays, day].sort() }); setDay(''); }}><Plus />{w.t('set.addHoliday')}</button></div></fieldset>
    <button className="btn main" disabled={busy}>{w.t('order.save')}</button>{note}</form>;
}
