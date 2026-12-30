import '@fontsource-variable/archivo/wdth.css';
import '@fontsource-variable/anek-bangla';
import './app.css';
import { StrictMode, useEffect, useMemo, useState } from 'react';
import { createRoot } from 'react-dom/client';
import { BrowserRouter, Navigate, Route, Routes } from 'react-router';
import { ApiError, call, type Me, type Status } from './api';
import type { Lang } from './messages';
import { Password, Setup } from './pages/Account';
import { Activity } from './pages/Activity';
import { Alerts } from './pages/Alerts';
import { Balance } from './pages/Balance';
import { Dashboard } from './pages/Dashboard';
import { Floor } from './pages/Floor';
import { Landing } from './pages/Landing';
import { Line } from './pages/Line';
import { Login } from './pages/Login';
import { Machines } from './pages/Machines';
import { NewOrder } from './pages/NewOrder';
import { Order } from './pages/Order';
import { Orders } from './pages/Orders';
import { Pay } from './pages/Pay';
import { Planning } from './pages/Planning';
import { PortalOrderPage, PortalOrders, PortalShell } from './pages/Portal';
import { Quality } from './pages/Quality';
import { Scan } from './pages/Scan';
import { Settings } from './pages/Settings';
import { Tickets } from './pages/Tickets';
import { recall, remember } from './Preferences';
import { Shell } from './Shell';
import { AppContext, can, words } from './ui';

function App() {
  const [lang, change] = useState<Lang>(() => (recall('lang') ?? (navigator.language.startsWith('bn') ? 'bn' : 'en')) === 'bn' ? 'bn' : 'en');
  const [me, keep] = useState<Me | null>();
  const [status, setStatus] = useState<Status>({ demo: false, needsSetup: false });
  // Remembered on the device, so that the scan page still opens when there is no network.
  const setMe = (m: Me | null) => { remember('me', JSON.stringify(m)); keep(m); };
  const w = useMemo(() => words(lang), [lang]);
  const setLang = (l: Lang) => { remember('lang', l); change(l); };
  useEffect(() => { document.documentElement.lang = lang; document.title = w.t('app.name'); }, [lang, w]);
  useEffect(() => {
    call<Me | null>('GET', '/auth/me').then(setMe, (e: ApiError) => {
      if (e.code !== 'network') return setMe(null);
      try { keep(JSON.parse(recall('me') ?? 'null') as Me | null); } catch { keep(null); }
    });
    call<Status>('GET', '/status').then(setStatus, () => undefined);
    const out = () => setMe(null);
    window.addEventListener('signed-out', out);
    return () => window.removeEventListener('signed-out', out);
  }, []);
  if (me === undefined) return null;
  const signOut = () => { void call('POST', '/auth/logout').catch(() => undefined).finally(() => setMe(null)); };
  const home = me?.role === 'buyer' ? '/portal' : '/dashboard';
  if (status.needsSetup && !me) return <AppContext value={{ w, me, setLang }}><Setup onDone={(m) => { setStatus({ ...status, needsSetup: false }); setMe(m); }} /></AppContext>;
  return <AppContext value={{ w, me, setLang }}>
    <Routes>
      <Route index element={<Landing />} />
      <Route path="login" element={me ? <Navigate to={home} replace /> : <Login onDone={setMe} demo={status.demo} />} />
      <Route element={!me ? <Navigate to="/login" replace /> : me.role === 'buyer' ? <PortalShell signOut={signOut} /> : <Navigate to="/dashboard" replace />}>
        <Route path="portal" element={<PortalOrders />} />
        <Route path="portal/orders/:id" element={<PortalOrderPage />} />
      </Route>
      <Route element={!me ? <Navigate to="/login" replace /> : me.role === 'buyer' ? <Navigate to="/portal" replace /> : <Shell signOut={signOut} />}>
        <Route path="dashboard" element={<Dashboard />} />
        <Route path="floor" element={<Floor />} />
        <Route path="lines/:id" element={<Line />} />
        <Route path="scan/:code?" element={<Scan />} />
        <Route path="orders" element={<Orders />} />
        <Route path="orders/new" element={<NewOrder />} />
        <Route path="orders/:id" element={<Order />} />
        <Route path="orders/:id/lays/:lay" element={<Tickets />} />
        <Route path="planning" element={<Planning />} />
        <Route path="machines" element={<Machines />} />
        <Route path="alerts" element={<Alerts />} />
        <Route path="password" element={<Password />} />
        <Route path="activity" element={me && can(me) ? <Activity /> : <Navigate to="/dashboard" replace />} />
        <Route path="settings/:tab?" element={me && can(me) ? <Settings /> : <Navigate to="/dashboard" replace />} />
        <Route path="quality" element={<Quality />} />
        <Route path="balance" element={<Balance />} />
        <Route path="pay" element={me && can(me, 'accounts') ? <Pay /> : <Navigate to="/dashboard" replace />} />
      </Route>
      <Route path="*" element={<Navigate to="/" replace />} />
    </Routes>
  </AppContext>;
}

const theme = recall('theme');
if (theme === 'light' || theme === 'dark') document.documentElement.dataset.theme = theme;
createRoot(document.getElementById('root')!).render(<StrictMode><BrowserRouter><App /></BrowserRouter></StrictMode>);
if ('serviceWorker' in navigator && import.meta.env.PROD) void navigator.serviceWorker.register('/sw.js').catch(() => undefined);
