import { HubConnectionBuilder, LogLevel } from '@microsoft/signalr';
import { useCallback, useEffect, useRef, useState, useSyncExternalStore } from 'react';

export type Text = { en: string; bn: string };
export type Role = 'manager' | 'cutting' | 'supervisor' | 'quality' | 'accounts' | 'buyer';
export type Me = { email: string; name: Text; role: Role; factory: string };
export type Status = { demo: boolean; needsSetup: boolean };
export type Step = { sequence: number; name: Text; machine: string; waiting: number; done: number; slowest: boolean };
export type Hour = { from: string; made: number; target: number; current: boolean };
export type Line = {
  id: number; name: Text; orderId: number | null; orderNumber: string | null; buyer: string | null; style: Text | null; operators: number; present: number; smv: number; made: number; targetNow: number; targetDay: number;
  efficiency: number; efficiencyRunning: number; targetEfficiency: number; stoppedMinutes: number; stopped: { reason: string; machine: string | null; from: string } | null; hours: Hour[]; steps: Step[];
};
export type Floor = { now: string; shiftOver: boolean; lines: Line[] };
export type LineDetail = { line: Line; balancedPerHour: number | null; people: { id: number; code: string; name: Text; present: boolean; pieces: number; seat: number | null }[]; stoppages: { reason: string; machine: string | null; from: string; to: string | null; minutes: number }[]; machines: { id: number; code: string; kind: string }[]; learning: Learning | null; next: { orderId: number; number: string; style: Text; pieces: number } | null };
export type Learning = { start: number; level: number; done: number[]; expected: number[] };
export type Rebalance = { before: number; after: number; steps: { sequence: number; name: Text; before: number; after: number }[]; moves: { operatorId: number; code: string; name: Text; from: Text | null; to: Text; toSequence: number; efficiency: number }[] };
export type Bundle = {
  code: string; orderNumber: string; style: Text; colour: Text; swatch: string; size: string; shade: string; roll: string; pieces: number; lineId: number | null; line: Text | null; complete: boolean; next: number | null;
  steps: { sequence: number; name: Text; machine: string; waiting: number; good: number; rejected: number; by: Text[] }[];
};
export type Risk = 'onTime' | 'tight' | 'late' | 'stalled';
export type Order = { id: number; number: string; buyer: string; style: Text; shipOn: string; pieces: number; cut: number; sewn: number; finished: number; packed: number; rejected: number; inRework: number; readyOn: string | null; risk: Risk | null };
export type SizeQuantity = { size: string; pieces: number };
export type Colour = { colour: Text; swatch: string; sizes: SizeQuantity[]; pieces?: number };
export type Lay = { id: number; colour: Text; swatch: string; number: number; plies: number; pieces: number; marker: SizeQuantity[]; cutAt: string | null; bundles: number };
export type OrderDetail = { order: Order; colours: Colour[]; lays: Lay[]; canFinish: number; canPack: number };
export type Ticket = { code: string; orderNumber: string; style: Text; colour: Text; size: string; shade: string; roll: string; pieces: number; lay: number };
export type Defect = { id: number; bundleCode: string; line: Text; operation: Text; operator: Text; type: string; pieces: number; at: string };
export type Inspection = { id: number; orderNumber: string; lot: number; sample: number; critical: number; major: number; majorAccept: number; minor: number; minorAccept: number; passed: boolean; inspector: string; at: string };
export type Quality = { days: number; sewn: number; defects: number; perHundred: number; byType: { key: string; pieces: number }[]; byOperator: { name: Text; code: string; line: Text; defects: number; sewn: number; perHundred: number }[]; open: Defect[]; inspections: Inspection[] };
export type StyleStep = { sequence: number; name: Text; machine: string; smv: number; paisaPerDozen: number };
export type Style = { id: number; code: string; name: Text; smv: number; operations: StyleStep[]; inUse: boolean };
export type Pack = { lineId: number; people: { code: string; name: Text }[]; bundles: Bundle[] };
export type Job = { orderId: number; pieces: number };
export type Queue = { lineId: number; jobs: Job[] };
export type BoardJob = Job & { left: number; sewn: number; start: string | null; end: string | null; running: boolean };
export type BoardOrder = { id: number; number: string; buyer: string; style: Text; swatch: string; pieces: number; planned: number; shipOn: string; readyOn: string | null; risk: Risk | null };
export type Board = { today: string; daysOff: string[]; lines: { id: number; name: Text; people: number; jobs: BoardJob[] }[]; orders: BoardOrder[] };
export type Alert = { id: number; kind: string; name: Text; path: string; value: number; limit: number; at: string; seenBy: string | null; seenAt: string | null; escalatedAt: string | null; endedAt: string | null };
export type Alerts = { new: number; open: Alert[]; ended: Alert[] };
export type Rule = { kind: string; limit: number; escalateAfter: number; enabled: boolean };
export type MachineState = 'good' | 'dueSoon' | 'overdue' | 'failing';
export type Machine = { id: number; code: string; kind: string; lineId: number; line: Text; serviceEveryDays: number; lastService: string; serviceOn: string; state: MachineState; breakdowns: number; lostMinutes: number; daysBetween: number | null; active: boolean; history: { day: string; note: string; by: string }[] };
export type Machines = { due: number; lostMinutes: number; machines: Machine[] };
export type PortalOrder = { id: number; number: string; style: Text; swatch: string; pieces: number; cut: number; sewn: number; finished: number; packed: number; shipOn: string; readyOn: string | null; risk: Risk | null; passed: number };
export type PortalDetail = { order: PortalOrder; colours: Colour[]; reports: Omit<Inspection, 'orderNumber'>[]; factory: string };
export type UserRow = { id: number; email: string; name: Text; role: Role; buyer: string | null; active: boolean };
export type OperatorRow = { id: number; code: string; name: Text; lineId: number; monthlyWage: number; machines: string[]; worked: string[]; active: boolean };
export type LineRow = { id: number; name: Text; targetEfficiency: number; people: number };
export type FactoryRow = { name: string; start: string; breakFrom: string; breakTo: string; end: string; weeklyHoliday: string; holidays: string[] };
export type Audit = { rows: { id: number; at: string; by: string; action: string; subject: string; values: string[] }[]; people: string[]; older: number | null };
export type Balance = { operators: number; smv: number; piecesPerHour: number; efficiency: number; stations: { operations: Text[]; machine: string; smv: number; operators: number; piecesPerHour: number; bottleneck: boolean }[] };
export type PayRow = { operatorId: number; code: string; name: Text; line: Text; days: number; pieces: number; earned: number; guaranteed: number; topUp: number; total: number; work: { operation: Text; style: string; pieces: number; paisaPerDozen: number }[] };
export type Pay = { year: number; month: number; workdays: number; total: number; topUp: number; rows: PayRow[] };

export type Waiting = { stoppedLines: number; coloursToPlan: number; laysToCut: number; piecesToFinish: number; piecesToPack: number; piecesToRepair: number; piecesToInspect: number; ordersToSchedule: number; machinesToService: number };
export type Overview = { now: string; made: number; targetNow: number; targetDay: number; efficiency: number; present: number; people: number; faultsPerHundred: number; faults: number; waiting: Waiting; days: { day: string; made: number; today: boolean; lines: { line: Text; made: number }[] }[] };
export type Hit = { kind: 'order' | 'operator' | 'bundle'; path: string; title: Text; detail: Text };

/** The server sends a code and values. The page turns them into a sentence in the reader's language. */
export class ApiError extends Error {
  constructor(readonly code: string, readonly values: string[] = []) { super(code); }
}

export async function call<T>(method: string, path: string, body?: unknown): Promise<T> {
  let reply: Response;
  try {
    reply = await fetch(`/api${path}`, { method, headers: body === undefined ? undefined : { 'content-type': 'application/json' }, body: body === undefined ? undefined : JSON.stringify(body) });
  } catch { throw new ApiError('network'); }
  if (reply.ok) return (reply.status === 204 ? null : await reply.json()) as T;
  if (reply.status === 401) window.dispatchEvent(new Event('signed-out'));
  if (reply.status === 403) throw new ApiError('forbidden');
  if (reply.status === 429) throw new ApiError('tooManyTries');
  const problem = await reply.json().catch(() => null) as { code?: string; values?: string[] } | null;
  throw new ApiError(problem?.code ?? 'unknown', problem?.values);
}

type Topic = 'line' | 'orders' | 'quality' | 'alerts' | 'machines';
const listeners = new Set<(topic: Topic, id?: number) => void>();
const watchers = new Set<() => void>();
let online = false;
const setOnline = (value: boolean) => { online = value; watchers.forEach((w) => w()); };
const tell = (topic: Topic, id?: number) => listeners.forEach((l) => l(topic, id));

/** One connection for the whole app. After a break everything on screen is asked for again. */
export function connect(): () => void {
  const hub = new HubConnectionBuilder().withUrl('/hub').withAutomaticReconnect({ nextRetryDelayInMilliseconds: () => 3000 }).configureLogging(LogLevel.None).build();
  hub.on('line', (id: number) => tell('line', id));
  hub.on('orders', () => tell('orders'));
  hub.on('quality', () => tell('quality'));
  hub.on('alerts', () => tell('alerts'));
  hub.on('machines', () => tell('machines'));
  hub.onreconnecting(() => setOnline(false));
  hub.onreconnected(() => { setOnline(true); for (const topic of ['line', 'orders', 'quality', 'alerts', 'machines'] as const) tell(topic); });
  let over = false;
  const start = () => { hub.start().then(() => setOnline(true)).catch(() => { if (!over) setTimeout(start, 3000); }); };
  start();
  return () => { over = true; setOnline(false); void hub.stop(); };
}
export const useOnline = () => useSyncExternalStore((w) => { watchers.add(w); return () => watchers.delete(w); }, () => online);

/** Loads a page's data and loads it again when the server says one of these topics changed. */
export function useApi<T>(path: string | null, topics: Topic[] = [], lineId?: number) {
  const [state, setState] = useState<{ path: string | null; data?: T; error?: ApiError }>({ path });
  const latest = useRef(0);
  const load = useCallback(async () => {
    if (!path) return;
    const mine = ++latest.current;
    try {
      const data = await call<T>('GET', path);
      if (mine === latest.current) setState({ path, data });
    } catch (e) {
      // Keep the last good figures on screen through a short break.
      if (mine === latest.current) setState((s) => (s.path === path && s.data ? s : { path, error: e as ApiError }));
    }
  }, [path]);
  const wanted = topics.join();
  useEffect(() => {
    void load();
    let timer: ReturnType<typeof setTimeout> | undefined;
    const onNews = (topic: Topic, id?: number) => {
      if (!wanted.split(',').includes(topic) || (lineId !== undefined && id !== undefined && id !== lineId)) return;
      timer ??= setTimeout(() => { timer = undefined; void load(); }, 150);
    };
    listeners.add(onNews);
    return () => { listeners.delete(onNews); clearTimeout(timer); latest.current++; };
  }, [load, wanted, lineId]);
  const current = state.path === path ? state : { path };
  return { data: current.data, error: current.error, reload: load, set: (data: T) => { latest.current++; setState({ path, data }); } };
}
