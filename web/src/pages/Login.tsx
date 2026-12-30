import { Shirt } from 'lucide-react';
import { useState } from 'react';
import { Link } from 'react-router';
import { call, type Me, type Role, type Step } from '../api';
import { LineStrip } from '../LineStrip';
import { Preferences } from '../Preferences';
import { Field, submit, useAction, useWords } from '../ui';

const roles: Role[] = ['manager', 'supervisor', 'cutting', 'quality', 'accounts', 'buyer'];
const step = (sequence: number, en: string, bn: string, waiting: number, slowest = false): Step => ({ sequence, name: { en, bn }, machine: '', waiting, done: 0, slowest });
const sample = [step(1, 'Join shoulder', 'কাঁধ জোড়া', 120), step(2, 'Attach collar', 'কলার লাগানো', 40), step(3, 'Attach sleeve', 'হাতা লাগানো', 160, true), step(4, 'Side seam', 'সাইড সেলাই', 20), step(5, 'Hem', 'হেম', 60)];

export function Login({ onDone, demo }: { onDone: (me: Me) => void; demo: boolean }) {
  const w = useWords();
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const { busy, run, note } = useAction();
  const enter = (mail: string, word: string) => run(async () => onDone(await call<Me>('POST', '/auth/login', { email: mail, password: word })));
  return <main className="login">
    <section className="entry">
      <div className="between"><Link className="brand" to="/"><span className="mark"><Shirt /></span><b>{w.t('app.name')}</b></Link><div className="actions tight"><Preferences /></div></div>
      <div className="entry-body"><h1>{w.t('login.heading')}</h1>
        <form onSubmit={submit(() => enter(email, password))}>
          <Field label={w.t('login.email')}><input type="email" autoComplete="username" required value={email} onChange={(e) => setEmail(e.target.value)} /></Field>
          <Field label={w.t('login.password')}><input type="password" autoComplete="current-password" required value={password} onChange={(e) => setPassword(e.target.value)} /></Field>
          <button className="btn main" disabled={busy}>{w.t('login.submit')}</button>
          {note}
        </form>
        {demo && <><p className="or">{w.t('login.demo')}</p>
        <div className="jobs">{roles.map((r) => <button key={r} className="btn" disabled={busy} onClick={() => enter(`${r}@garments.demo`, 'floor-demo')}>{w.t(`role.${r}`)}</button>)}</div></>}
      </div>
      {demo ? <p className="soft">{w.t('land.invented')}</p> : <span />}
    </section>
    <section className="story"><div><h2>{w.t('login.title')}</h2><p>{w.t('login.lead')}</p></div><LineStrip steps={sample} /></section>
  </main>;
}
