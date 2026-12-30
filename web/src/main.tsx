import '@fontsource-variable/archivo/wdth.css';
import '@fontsource-variable/anek-bangla';
import './app.css';
import { ChartNoAxesColumn, ClipboardList, LogOut, ScanLine, Shirt, ShieldCheck, UsersRound, Wallet, type LucideIcon } from 'lucide-react';
import { StrictMode, useEffect, useMemo, useState } from 'react';
import { createRoot } from 'react-dom/client';
import { BrowserRouter, Navigate, NavLink, Outlet, Route, Routes } from 'react-router';
import { call, connect, type Me, type Role } from './api';
import type { Key, Lang } from './messages';
import { Balance } from './pages/Balance';
import { Floor } from './pages/Floor';
import { Line } from './pages/Line';
import { Login } from './pages/Login';
import { NewOrder } from './pages/NewOrder';
import { Order } from './pages/Order';
import { Orders } from './pages/Orders';
import { Pay } from './pages/Pay';
import { Quality } from './pages/Quality';
import { Scan } from './pages/Scan';
import { Tickets } from './pages/Tickets';
import { Preferences, recall, remember } from './Preferences';
import { AppContext, useMe, useWords, words } from './ui';

const menu: { to: string; label: Key; icon: LucideIcon; roles?: Role[] }[] = [
  { to: '/', label: 'nav.floor', icon: ChartNoAxesColumn },
  { to: '/scan', label: 'nav.scan', icon: ScanLine },
  { to: '/orders', label: 'nav.orders', icon: ClipboardList },
  { to: '/quality', label: 'nav.quality', icon: ShieldCheck },
  { to: '/balance', label: 'nav.balance', icon: UsersRound },
  { to: '/pay', label: 'nav.pay', icon: Wallet, roles: ['manager', 'accounts'] },
];

function Shell({ setLang, signOut }: { setLang: (l: Lang) => void; signOut: () => void }) {
  const w = useWords();
  const me = useMe();
  useEffect(connect, []);
  return <div className="shell">
    <aside className="side">
      <div className="brand"><Shirt /><b>{w.t('app.name')}</b></div>
      <nav aria-label={w.t('nav.menu')}>
        {menu.filter((m) => !m.roles || m.roles.includes(me.role)).map((m) => <NavLink key={m.to} to={m.to} end={m.to === '/'}><m.icon /><span>{w.t(m.label)}</span></NavLink>)}
      </nav>
      <div className="who">
        <div className="person"><b>{w.text(me.name)}</b><small>{w.t(`role.${me.role}`)}</small></div>
        <Preferences setLang={setLang} />
        <button className="btn quiet square" onClick={signOut} aria-label={w.t('nav.signOut')} title={w.t('nav.signOut')}><LogOut /></button>
      </div>
    </aside>
    <main><Outlet /></main>
  </div>;
}

function App() {
  const [lang, change] = useState<Lang>(() => (recall('lang') ?? (navigator.language.startsWith('bn') ? 'bn' : 'en')) === 'bn' ? 'bn' : 'en');
  const [me, setMe] = useState<Me | null>();
  const w = useMemo(() => words(lang), [lang]);
  const setLang = (l: Lang) => { remember('lang', l); change(l); };
  useEffect(() => { document.documentElement.lang = lang; document.title = w.t('app.name'); }, [lang, w]);
  useEffect(() => {
    call<Me | null>('GET', '/auth/me').then(setMe, () => setMe(null));
    const out = () => setMe(null);
    window.addEventListener('signed-out', out);
    return () => window.removeEventListener('signed-out', out);
  }, []);
  if (me === undefined) return null;
  return <AppContext value={{ w, me, setLang }}>
    {me === null ? <Login onDone={setMe} setLang={setLang} /> : <Routes>
      <Route element={<Shell setLang={setLang} signOut={() => { void call('POST', '/auth/logout').finally(() => setMe(null)); }} />}>
        <Route index element={<Floor />} />
        <Route path="lines/:id" element={<Line />} />
        <Route path="scan/:code?" element={<Scan />} />
        <Route path="orders" element={<Orders />} />
        <Route path="orders/new" element={<NewOrder />} />
        <Route path="orders/:id" element={<Order />} />
        <Route path="orders/:id/lays/:lay" element={<Tickets />} />
        <Route path="quality" element={<Quality />} />
        <Route path="balance" element={<Balance />} />
        <Route path="pay" element={<Pay />} />
        <Route path="*" element={<Navigate to="/" replace />} />
      </Route>
    </Routes>}
  </AppContext>;
}

const theme = recall('theme');
if (theme === 'light' || theme === 'dark') document.documentElement.dataset.theme = theme;
createRoot(document.getElementById('root')!).render(<StrictMode><BrowserRouter><App /></BrowserRouter></StrictMode>);
