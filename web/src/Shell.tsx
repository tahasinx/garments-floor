import { CalendarRange, ChartNoAxesColumn, ChevronsUpDown, ClipboardList, History, House, KeyRound, LayoutDashboard, LogOut, Menu, PanelLeft, ScanLine, Search, Settings2, Shirt, ShieldCheck, Ticket, UserRound, UsersRound, Wallet, Wrench, X, type LucideIcon } from 'lucide-react';
import { useEffect, useRef, useState, type ReactNode } from 'react';
import { Link, NavLink, Outlet, useLocation, useNavigate } from 'react-router';
import { call, connect, useApi, type Hit, type Overview, type Role, type Waiting } from './api';
import type { Key } from './messages';
import { useScans, useSending } from './offline';
import { AlertBell } from './pages/Alerts';
import { Preferences, recall, remember } from './Preferences';
import { can, useMe, useWords } from './ui';

/** A tint says which part of the factory something belongs to, on every page. */
export type Part = 'floor' | 'cut' | 'order' | 'quality' | 'balance' | 'pay';
export function Tile({ part, icon: Icon }: { part?: Part; icon: LucideIcon }) {
  return <span className={`tile ${part ? `p-${part}` : ''}`} aria-hidden="true"><Icon /></span>;
}
type Item = { to: string; label: Key; icon: LucideIcon; part?: Part; roles?: Role[]; count?: (w: Waiting) => number; for?: Role };
const groups: { title: Key; items: Item[] }[] = [
  { title: 'nav.overview', items: [{ to: '/dashboard', label: 'nav.dashboard', icon: LayoutDashboard }] },
  { title: 'nav.production', items: [
    { to: '/floor', label: 'nav.floor', icon: ChartNoAxesColumn, part: 'floor', count: (w) => w.stoppedLines, for: 'supervisor' },
    { to: '/scan', label: 'nav.scan', icon: ScanLine, part: 'cut' },
    { to: '/planning', label: 'nav.planning', icon: CalendarRange, part: 'order', count: (w) => w.ordersToSchedule, for: 'manager' },
    { to: '/quality', label: 'nav.quality', icon: ShieldCheck, part: 'quality', count: (w) => w.piecesToRepair, for: 'quality' },
    { to: '/balance', label: 'nav.balance', icon: UsersRound, part: 'balance' },
    { to: '/machines', label: 'nav.machines', icon: Wrench, part: 'cut', count: (w) => w.machinesToService, for: 'supervisor' }] },
  { title: 'nav.office', items: [
    { to: '/orders', label: 'nav.orders', icon: ClipboardList, part: 'order', count: (w) => w.laysToCut, for: 'cutting' },
    { to: '/pay', label: 'nav.pay', icon: Wallet, part: 'pay', roles: ['accounts'] },
    { to: '/activity', label: 'nav.activity', icon: History, roles: ['manager'] },
    { to: '/settings', label: 'nav.settings', icon: Settings2, roles: ['manager'] }] },
];

function AccountMenu({ signOut, children }: { signOut: () => void; children: ReactNode }) {
  const w = useWords();
  const me = useMe();
  const [open, setOpen] = useState(false);
  const box = useRef<HTMLDivElement>(null);
  useEffect(() => {
    if (!open) return;
    const away = (e: Event) => { if (!box.current?.contains(e.target as Node)) setOpen(false); };
    const key = (e: KeyboardEvent) => { if (e.key === 'Escape') { setOpen(false); box.current?.querySelector('button')?.focus(); } };
    document.addEventListener('pointerdown', away); document.addEventListener('keydown', key);
    return () => { document.removeEventListener('pointerdown', away); document.removeEventListener('keydown', key); };
  }, [open]);
  return <div ref={box} className="me">
    <button className="who" aria-expanded={open} aria-label={w.t('nav.account', { name: w.text(me.name) })} onClick={() => setOpen(!open)}>{children}</button>
    {open && <div className="pop"><Link to="/"><House />{w.t('nav.home')}</Link><Link to="/password"><KeyRound />{w.t('nav.password')}</Link><button onClick={signOut}><LogOut />{w.t('nav.signOut')}</button></div>}
  </div>;
}

const kinds = { order: [ClipboardList, 'order'], bundle: [Ticket, 'cut'], operator: [UserRound, 'balance'] } as const;
function Palette({ close }: { close: () => void }) {
  const w = useWords();
  const me = useMe();
  const go = useNavigate();
  const dialog = useRef<HTMLDialogElement>(null);
  const [text, setText] = useState('');
  const [hits, setHits] = useState<Hit[]>([]);
  const [at, setAt] = useState(0);
  useEffect(() => { dialog.current?.showModal(); }, []);
  useEffect(() => {
    let live = true;
    const wait = setTimeout(async () => {
      const found = text.trim().length < 2 ? [] : await call<Hit[]>('GET', `/search?q=${encodeURIComponent(text)}`).catch(() => []);
      if (live) { setHits(found); setAt(0); }
    }, 160);
    return () => { live = false; clearTimeout(wait); };
  }, [text]);
  const pages = groups.flatMap((g) => g.items).filter((i) => (!i.roles || can(me, ...i.roles)) && w.t(i.label).toLowerCase().includes(text.trim().toLowerCase()));
  const rows = [
    ...pages.map((p) => ({ to: p.to, title: w.t(p.label), detail: w.t('search.page'), icon: p.icon, part: p.part })),
    ...hits.map((h) => ({ to: h.path, title: w.text(h.title), detail: w.text(h.detail), icon: kinds[h.kind][0], part: kinds[h.kind][1] as Part })),
  ];
  return <dialog ref={dialog} className="palette" aria-label={w.t('search.open')} onClose={close} onClick={(e) => e.target === dialog.current && close()}>
    <header><Search /><input autoFocus value={text} placeholder={w.t('search.hint')} aria-label={w.t('search.open')} onChange={(e) => setText(e.target.value)} onKeyDown={(e) => {
      if (e.key === 'ArrowDown') { e.preventDefault(); setAt((n) => Math.min(n + 1, rows.length - 1)); }
      if (e.key === 'ArrowUp') { e.preventDefault(); setAt((n) => Math.max(n - 1, 0)); }
      if (e.key === 'Enter' && rows[at]) { void go(rows[at].to); close(); }
    }} /><button className="btn quiet square" aria-label={w.t('search.close')} onClick={close}><X /></button></header>
    <div className="hits">{rows.length === 0 && <p>{w.t('search.none')}</p>}
      {rows.map((r, i) => <Link key={r.to + r.title} to={r.to} className={i === at ? 'on' : ''} onMouseEnter={() => setAt(i)} onClick={close}><Tile part={r.part} icon={r.icon} />{r.title}<small>{r.detail}</small></Link>)}</div>
  </dialog>;
}

export function Shell({ signOut }: { signOut: () => void }) {
  const w = useWords();
  const me = useMe();
  const { pathname } = useLocation();
  const overview = useApi<Overview>('/overview', ['line', 'orders', 'quality']);
  const [slim, setSlim] = useState(() => recall('slim') === 'true');
  const [open, setOpen] = useState(false);
  const [finding, setFinding] = useState(false);
  useEffect(connect, []);
  useSending(me.email, can(me, 'supervisor'));
  const unsent = useScans().length;
  useEffect(() => { setOpen(false); window.scrollTo(0, 0); }, [pathname]);
  useEffect(() => {
    const key = (e: KeyboardEvent) => {
      if ((e.metaKey || e.ctrlKey) && e.key.toLowerCase() === 'k') { e.preventDefault(); setFinding(true); }
      if (e.key === 'Escape') setOpen(false);
    };
    document.addEventListener('keydown', key);
    return () => document.removeEventListener('keydown', key);
  }, []);
  return <div className="shell" data-slim={slim} data-open={open}>
    <a className="skip" href="#main">{w.t('nav.skip')}</a>
    <button className="scrim" tabIndex={-1} aria-label={w.t('nav.close')} onClick={() => setOpen(false)} />
    <aside className="side">
      <Link className="brand" to="/dashboard" aria-label={w.t('nav.dashboard')}><span className="mark"><Shirt /></span><span className="brand-text"><b>{w.t('app.name')}</b>{me.factory && <small>{me.factory}</small>}</span></Link>
      <nav aria-label={w.t('nav.menu')}>{groups.map((g) => <div key={g.title} className="group"><p>{w.t(g.title)}</p>
        {g.items.filter((i) => !i.roles || can(me, ...i.roles)).map((i) => {
          const n = overview.data && i.count && can(me, i.for!) ? i.count(overview.data.waiting) : 0;
          const mine = i.to === '/scan' ? unsent : n;
          return <NavLink key={i.to} to={i.to} title={slim ? w.t(i.label) : undefined}><i.icon /><span className="label">{w.t(i.label)}</span>{mine > 0 && <span className="n" aria-label={w.t('nav.waiting', { n: mine })}>{w.n(mine)}</span>}</NavLink>;
        })}</div>)}</nav>
      <AccountMenu signOut={signOut}><span className="face" aria-hidden="true">{[...w.text(me.name)][0]}</span><span className="label"><b>{w.text(me.name)}</b><small>{w.t(`role.${me.role}`)}</small></span><ChevronsUpDown className="more" /></AccountMenu>
    </aside>
    <div className="page">
      <header className="top">
        <button className="btn quiet square only-small" aria-label={w.t('nav.open')} aria-expanded={open} onClick={() => setOpen(true)}><Menu /></button>
        <button className="btn quiet square only-wide" aria-label={w.t(slim ? 'nav.widen' : 'nav.narrow')} onClick={() => { remember('slim', String(!slim)); setSlim(!slim); }}><PanelLeft /></button>
        <button className="btn find" onClick={() => setFinding(true)}><Search />{w.t('search.open')}<kbd className="only-wide">Ctrl K</kbd></button>
        <span className="gap" /><AlertBell /><Preferences />
      </header>
      <main id="main"><Outlet /></main>
    </div>
    {finding && <Palette close={() => setFinding(false)} />}
  </div>;
}
