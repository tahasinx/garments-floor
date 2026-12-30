import { Shirt } from 'lucide-react';
import { useState } from 'react';
import { call, type Me, type Role, type Step } from '../api';
import { LineStrip } from '../LineStrip';
import { Preferences } from '../Preferences';
import type { Lang } from '../messages';
import { Field, submit, useAction, useWords } from '../ui';

const roles: Role[] = ['manager', 'supervisor', 'cutting', 'quality', 'accounts'];
const step = (sequence: number, en: string, bn: string, waiting: number, slowest = false): Step => ({ sequence, name: { en, bn }, machine: '', waiting, done: 0, slowest });
const sample = [step(1, 'Join shoulder', 'কাঁধ জোড়া', 120), step(2, 'Attach collar', 'কলার লাগানো', 40), step(3, 'Attach sleeve', 'হাতা লাগানো', 160, true), step(4, 'Side seam', 'সাইড সেলাই', 20), step(5, 'Hem', 'হেম', 60)];

export function Login({ onDone, setLang }: { onDone: (me: Me) => void; setLang: (l: Lang) => void }) {
  const w = useWords();
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const { busy, run, note } = useAction();
  const enter = (mail: string, word: string) => run(async () => onDone(await call<Me>('POST', '/auth/login', { email: mail, password: word })));
  return <div className="login">
    <section className="story">
      <div className="brand"><Shirt /><b>{w.t('app.name')}</b></div>
      <div><h1>{w.t('login.title')}</h1><p>{w.t('login.lead')}</p></div>
      <LineStrip steps={sample} />
    </section>
    <section className="entry">
      <div className="prefs"><Preferences setLang={setLang} /></div>
      <form onSubmit={submit(() => enter(email, password))}>
        <Field label={w.t('login.email')}><input type="email" autoComplete="username" required value={email} onChange={(e) => setEmail(e.target.value)} /></Field>
        <Field label={w.t('login.password')}><input type="password" autoComplete="current-password" required value={password} onChange={(e) => setPassword(e.target.value)} /></Field>
        <button className="btn main" disabled={busy}>{w.t('login.submit')}</button>
        {note}
      </form>
      <div className="demo"><p>{w.t('login.demo')}</p><div>{roles.map((r) => <button key={r} className="btn" disabled={busy} onClick={() => enter(`${r}@garments.demo`, 'floor-demo')}>{w.t(`role.${r}`)}</button>)}</div></div>
    </section>
  </div>;
}
