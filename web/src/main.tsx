import '@fontsource-variable/archivo/wdth.css';
import '@fontsource-variable/anek-bangla';
import './app.css';
import { StrictMode, useEffect, useMemo, useState } from 'react';
import { createRoot } from 'react-dom/client';
import { BrowserRouter, Navigate, Route, Routes } from 'react-router';
import { call, type Me } from './api';
import type { Lang } from './messages';
import { Balance } from './pages/Balance';
import { Dashboard } from './pages/Dashboard';
import { Floor } from './pages/Floor';
import { Landing } from './pages/Landing';
import { Line } from './pages/Line';
import { Login } from './pages/Login';
import { NewOrder } from './pages/NewOrder';
import { Order } from './pages/Order';
import { Orders } from './pages/Orders';
import { Pay } from './pages/Pay';
import { Quality } from './pages/Quality';
import { Scan } from './pages/Scan';
import { Tickets } from './pages/Tickets';
import { recall, remember } from './Preferences';
import { Shell } from './Shell';
import { AppContext, can, words } from './ui';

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
    <Routes>
      <Route index element={<Landing />} />
      <Route path="login" element={me ? <Navigate to="/dashboard" replace /> : <Login onDone={setMe} />} />
      <Route element={me ? <Shell signOut={() => { void call('POST', '/auth/logout').finally(() => setMe(null)); }} /> : <Navigate to="/login" replace />}>
        <Route path="dashboard" element={<Dashboard />} />
        <Route path="floor" element={<Floor />} />
        <Route path="lines/:id" element={<Line />} />
        <Route path="scan/:code?" element={<Scan />} />
        <Route path="orders" element={<Orders />} />
        <Route path="orders/new" element={<NewOrder />} />
        <Route path="orders/:id" element={<Order />} />
        <Route path="orders/:id/lays/:lay" element={<Tickets />} />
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
