import { ArrowRight, CalendarRange, ChartNoAxesColumn, CircleCheck, ClipboardList, Code, LayoutDashboard, LogIn, PackageCheck, Scissors, Shirt, ShieldCheck, Store, UsersRound, Wallet, Wrench, type LucideIcon } from 'lucide-react';
import { useContext } from 'react';
import { Link } from 'react-router';
import type { Key } from '../messages';
import { Preferences } from '../Preferences';
import { Tile, type Part } from '../Shell';
import { AppContext, useWords } from '../ui';

const SOURCE = 'https://github.com/tahasinx/garments-floor';
const flow: [Part, LucideIcon, Key, Key][] = [
  ['cut', Scissors, 'land.cut', 'land.cutText'], ['floor', Shirt, 'land.sew', 'land.sewText'], ['quality', ShieldCheck, 'land.check', 'land.checkText'], ['order', PackageCheck, 'land.pack', 'land.packText'], ['pay', Wallet, 'land.payStep', 'land.payText'],
];
const modules: [Part, LucideIcon, Key, Key][] = [
  ['floor', ChartNoAxesColumn, 'nav.floor', 'land.mFloor'], ['cut', Scissors, 'land.mCut', 'land.mCutText'], ['order', ClipboardList, 'nav.orders', 'land.mOrders'],
  ['order', CalendarRange, 'nav.planning', 'land.mPlan'], ['cut', Wrench, 'nav.machines', 'land.mMachines'], ['balance', Store, 'land.mPortal', 'land.mPortalText'],
  ['quality', ShieldCheck, 'nav.quality', 'land.mQuality'], ['balance', UsersRound, 'nav.balance', 'land.mBalance'], ['pay', Wallet, 'pay.title', 'land.mPay'],
];
const rules: [Key, Key][] = [['land.r1', 'land.r1Text'], ['land.r2', 'land.r2Text'], ['land.r3', 'land.r3Text'], ['land.r4', 'land.r4Text'], ['land.offline', 'land.offlineText']];

function Shot({ name, alt }: { name: string; alt: string }) {
  const { lang } = useWords();
  return <>{(['light', 'dark'] as const).map((mode) => <img key={mode} className={`shot in-${mode}`} src={`/shots/${name}-${lang}-${mode}.webp`} alt={alt} width={1360} height={850} />)}</>;
}

export function Landing() {
  const { w, me } = useContext(AppContext);
  const enter = me ? (me.role === 'buyer' ? '/portal' : '/dashboard') : '/login';
  return <div className="land">
    <header className="land-top"><div className="wrap">
      <Link className="brand" to="/"><span className="mark"><Shirt /></span><b>{w.t('app.name')}</b></Link>
      <nav aria-label={w.t('land.sections')}><a href="#flow">{w.t('land.how')}</a><a href="#modules">{w.t('land.modules')}</a><a href="#rules">{w.t('land.rules')}</a><a href={SOURCE}>{w.t('land.source')}</a></nav>
      <Preferences /><Link className="btn main" to={enter}><LogIn />{w.t(me ? 'land.app' : 'login.submit')}</Link>
    </div></header>
    <main>
      <div className="hero"><div className="wrap">
        <div className="hero-text"><h1>{w.t('land.title')}</h1><div><p>{w.t('land.lead')}</p><div className="actions"><Link className="btn chalk" to={enter}><LayoutDashboard />{w.t(me ? 'land.app' : 'land.demo')}</Link><a className="btn" href={SOURCE}><Code />{w.t('land.source')}</a></div></div></div>
        <Shot name="floor" alt={w.t('land.shot')} />
      </div></div>
      <div className="part wrap" id="flow"><h2>{w.t('land.flowTitle')}</h2><p className="lead">{w.t('land.flowLead')}</p>
        <ol className="flow">{flow.map(([part, icon, name, text]) => <li key={name}><Tile part={part} icon={icon} /><h3>{w.t(name)}</h3><p>{w.t(text)}</p></li>)}</ol></div>
      <div className="part wrap" id="modules"><h2>{w.t('land.modulesTitle')}</h2><p className="lead">{w.t('land.modulesLead')}</p>
        <div className="mods">{modules.map(([part, icon, name, text]) => <div key={name}><Tile part={part} icon={icon} /><h3>{w.t(name)}</h3><p>{w.t(text)}</p></div>)}</div></div>
      <div className="part wrap duo" id="rules"><div><h2>{w.t('land.rulesTitle')}</h2><ul>{rules.map(([name, text]) => <li key={name}><CircleCheck /><span><b>{w.t(name)}</b> {w.t(text)}</span></li>)}</ul></div><Shot name="dashboard" alt={w.t('land.shotDash')} /></div>
      <div className="last"><div className="wrap"><div><h2>{w.t('land.last')}</h2><p>{w.t('land.lastText')}</p></div><Link className="btn chalk" to={enter}>{w.t(me ? 'land.app' : 'land.demo')}<ArrowRight /></Link></div></div>
    </main>
    <footer className="wrap"><span>{w.t('land.invented')}</span><a href={SOURCE}>{w.t('land.source')}</a></footer>
  </div>;
}
