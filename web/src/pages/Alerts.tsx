import { Bell, BellOff, BellRing, CircleCheck, CirclePause, Clock, Hand, Layers, ShieldAlert, TrendingDown, TriangleAlert, Wrench, type LucideIcon } from 'lucide-react';
import { useEffect, useRef, useState } from 'react';
import { Link } from 'react-router';
import { call, useApi, type Alert, type Alerts as Data, type Rule } from '../api';
import type { Key } from '../messages';
import { Tile, type Part } from '../Shell';
import { Head, Loaded, NumberInput, submit, Tag, useAction, useCan, useWords } from '../ui';

const looks: Record<string, [LucideIcon, Part]> = { lineStopped: [CirclePause, 'floor'], lineBehind: [TrendingDown, 'floor'], pileUp: [Layers, 'balance'], faultRate: [ShieldAlert, 'quality'], shipmentLate: [Clock, 'order'], serviceDue: [Wrench, 'cut'] };
export const sentence = (w: ReturnType<typeof useWords>, a: Alert) => w.t(a.kind === 'serviceDue' && a.value === 0 ? 'alert.serviceDate' : `alert.${a.kind}` as Key, { name: w.text(a.name), n: a.value });

export function Alerts() {
  const w = useWords();
  const canRule = useCan();
  const page = useApi<Data>('/alerts', ['alerts']);
  const { busy, run, note } = useAction();
  return <><Head title={w.t('alert.title')} lead={w.t('alert.lead')}><Notify /></Head>
    <Loaded from={page}>{(d) => <>{note}
      <section className="card"><h2>{w.t('alert.open')}</h2>{d.open.length === 0 ? <p className="empty"><CircleCheck />{w.t('alert.none')}</p> : <ul className="list alerts">{d.open.map((a) => { const [icon, part] = looks[a.kind] ?? [TriangleAlert, 'floor']; return <li key={a.id} className={a.seenAt ? 'seen' : ''}><Tile part={part} icon={icon} />
        <div><Link to={a.path}>{sentence(w, a)}</Link><small>{w.t('alert.since', { time: w.moment(a.at) })}{a.seenAt && `, ${w.t('alert.taken', { name: a.seenBy!, time: w.time(a.seenAt) })}`}</small></div>
        {a.escalatedAt && !a.seenAt && <Tag tone="bad" icon={TriangleAlert}>{w.t('alert.escalated')}</Tag>}
        {!a.seenAt && <button className="btn" disabled={busy} onClick={() => run(async () => page.set(await call<Data>('POST', `/alerts/${a.id}/seen`)))}><Hand />{w.t('alert.take')}</button>}</li>; })}</ul>}</section>
      {d.ended.length > 0 && <section className="card"><h2>{w.t('alert.ended')}</h2><ul className="rows">{d.ended.map((a) => <li key={a.id}><div><b>{sentence(w, a)}</b><small>{w.moment(a.at)} – {w.time(a.endedAt!)}</small></div></li>)}</ul></section>}
    </>}</Loaded>
    {canRule && <Rules />}</>;
}

function Rules() {
  const w = useWords();
  const rules = useApi<Rule[]>('/alert-rules');
  return <section className="card"><h2>{w.t('rule.title')}</h2><Loaded from={rules}>{(list) => <ul className="rules">{list.map((r) => <RuleForm key={r.kind} rule={r} />)}</ul>}</Loaded></section>;
}
function RuleForm({ rule }: { rule: Rule }) {
  const w = useWords();
  const [form, setForm] = useState(rule);
  const [saved, setSaved] = useState(rule);
  const { busy, run, note } = useAction();
  const dirty = JSON.stringify(form) !== JSON.stringify(saved);
  return <li><form onSubmit={submit(() => run(async () => { const next = { ...form, limit: form.limit || 0, escalateAfter: form.escalateAfter || 0 }; await call('PUT', '/alert-rules', next); setSaved(next); setForm(next); return w.t('rule.saved'); }))}>
    <label className="tick"><input type="checkbox" checked={form.enabled} onChange={(e) => setForm({ ...form, enabled: e.target.checked })} /><b>{w.t(`rule.${rule.kind}` as Key)}</b></label>
    {rule.kind !== 'serviceDue' && <label className="small-field"><span>{w.t('rule.limit')}</span><NumberInput value={form.limit} disabled={!form.enabled} onChange={(limit) => setForm({ ...form, limit })} /></label>}
    <label className="small-field"><span>{w.t('rule.escalate')}</span><NumberInput min={1} value={form.escalateAfter} disabled={!form.enabled} onChange={(escalateAfter) => setForm({ ...form, escalateAfter })} /></label>
    <button className="btn" disabled={busy || !dirty}>{w.t('order.save')}</button>{note}</form></li>;
}

const wantsNotice = () => { try { return localStorage.getItem('notify') === 'yes'; } catch { return false; } };
function Notify() {
  const w = useWords();
  const [state, setState] = useState(() => ('Notification' in window ? (Notification.permission === 'granted' && !wantsNotice() ? 'default' : Notification.permission) : 'none'));
  if (state === 'none') return null;
  if (state === 'denied') return <span className="soft with-icon"><BellOff />{w.t('alert.notifyBlocked')}</span>;
  if (state === 'granted') return <span className="soft with-icon"><BellRing />{w.t('alert.notifyOn')}</span>;
  return <button className="btn" onClick={async () => { const answer = await Notification.requestPermission(); try { localStorage.setItem('notify', answer === 'granted' ? 'yes' : 'no'); } catch { /* private window */ } setState(answer); }}><Bell />{w.t('alert.notify')}</button>;
}

/** The bell in the top bar. It also shows new alerts on the device, once the person has asked for that. */
export function AlertBell() {
  const w = useWords();
  const alerts = useApi<Data>('/alerts', ['alerts']);
  const known = useRef<Set<number> | null>(null);
  useEffect(() => {
    if (!alerts.data) return;
    const fresh = alerts.data.open.filter((a) => !a.seenAt && known.current && !known.current.has(a.id));
    known.current = new Set([...(known.current ?? []), ...alerts.data.open.map((a) => a.id)]);
    if ('Notification' in window && Notification.permission === 'granted' && wantsNotice()) for (const a of fresh) try { new Notification(sentence(w, a), { tag: `alert-${a.id}`, icon: '/icon-192.png' }); } catch { /* phones allow this only from a service worker */ void navigator.serviceWorker?.ready.then((s) => s.showNotification(sentence(w, a), { tag: `alert-${a.id}`, icon: '/icon-192.png' })); }
  }, [alerts.data, w]);
  const n = alerts.data?.new ?? 0;
  return <Link className="btn quiet square bell" to="/alerts" aria-label={n > 0 ? w.t('alert.new', { n }) : w.t('nav.alerts')} title={w.t('nav.alerts')}>{n > 0 ? <BellRing /> : <Bell />}{n > 0 && <span className="dot">{w.n(n)}</span>}</Link>;
}
