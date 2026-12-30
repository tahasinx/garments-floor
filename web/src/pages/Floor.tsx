import { CircleCheck, CirclePause, Maximize, Minimize, TrendingDown, Wifi, WifiOff } from 'lucide-react';
import { useState } from 'react';
import { Link } from 'react-router';
import { useApi, useOnline, type Floor as FloorData, type Line } from '../api';
import { LineStrip } from '../LineStrip';
import type { Key } from '../messages';
import { Head, Loaded, Tag, useWords } from '../ui';

export function Pace({ line, now }: { line: Line; now: string }) {
  const w = useWords();
  if (line.stopped) return <Tag tone="bad" icon={CirclePause}>{w.t(`stop.${line.stopped.reason}` as Key)}{line.stopped.machine && ` ${line.stopped.machine}`}, {w.t('line.stopped', { n: Math.max(0, Math.round((Date.parse(now) - Date.parse(line.stopped.from)) / 60000)) })}</Tag>;
  if (!line.orderId) return null;
  const gap = line.made - line.targetNow;
  if (gap < 0) return <Tag tone={gap < -line.targetNow * 0.1 ? 'bad' : 'warn'} icon={TrendingDown}>{w.t('line.behind', { n: -gap })}</Tag>;
  return <Tag tone="good" icon={CircleCheck}>{gap === 0 ? w.t('line.onTarget') : w.t('line.ahead', { n: gap })}</Tag>;
}

export function Floor() {
  const w = useWords();
  const online = useOnline();
  const floor = useApi<FloorData>('/floor', ['line', 'orders']);
  const [board, setBoard] = useState(false);
  const toggle = () => {
    setBoard(!board);
    if (board) { if (document.fullscreenElement) void document.exitFullscreen(); } else void document.documentElement.requestFullscreen?.().catch(() => undefined);
  };
  return <div className={board ? 'board' : undefined}><Loaded from={floor}>{(f) => <>
    <Head title={w.t('floor.title')} lead={f.shiftOver ? w.t('floor.over') : undefined}>
      <time className="wall">{w.time(f.now)}</time>
      {online ? <Tag tone="good" icon={Wifi}>{w.t('floor.live')}</Tag> : <Tag tone="warn" icon={WifiOff}>{w.t('floor.offline')}</Tag>}
      <button className="btn" onClick={toggle}>{board ? <Minimize /> : <Maximize />}{w.t(board ? 'floor.leaveBoard' : 'floor.board')}</button>
    </Head>
    <div className="lines">{f.lines.map((l) => <article key={l.id} className="line">
      <div className="line-head">
        <h2><Link to={`/lines/${l.id}`}>{w.text(l.name)}</Link></h2>
        <p>{l.style && <>{w.text(l.style)}, {l.buyer} {l.orderNumber}</>}</p>
        <Pace line={l} now={f.now} />
      </div>
      {!l.orderId ? <p className="soft idle">{w.t('line.idle')}</p> : <><div className="line-numbers">
        <p className="made"><b>{w.n(l.made)}</b><small>{w.t('line.target', { n: l.targetNow })}</small></p>
        <div className="day" role="img" aria-label={`${w.t('line.made')} ${w.n(l.made)}, ${w.t('line.day')} ${w.n(l.targetDay)}`}>
          <i style={{ width: `${Math.min(100, (l.made / Math.max(1, l.targetDay)) * 100)}%` }} /><s style={{ left: `${Math.min(100, (l.targetNow / Math.max(1, l.targetDay)) * 100)}%` }} />
        </div>
        <dl><div><dt>{w.t('line.day')}</dt><dd>{w.n(l.targetDay)}</dd></div><div><dt>{w.t('line.efficiency')}</dt><dd>{w.percent(l.efficiency)}</dd></div><div><dt>{w.t('line.present')}</dt><dd>{w.t('line.ofPeople', { n: l.present, all: l.operators })}</dd></div></dl>
      </div>
      <LineStrip steps={l.steps} stopped={!!l.stopped} /></>}
    </article>)}</div>
  </>}</Loaded></div>;
}
