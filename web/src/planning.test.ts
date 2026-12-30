import { expect, test } from 'vitest';
import { moveJob } from './pages/Planning';

const queues = [{ lineId: 1, jobs: [{ orderId: 1, pieces: 100 }, { orderId: 4, pieces: 50 }] }, { lineId: 2, jobs: [{ orderId: 2, pieces: 80 }, { orderId: 5, pieces: 20 }] }];
const show = (q: typeof queues) => q.map((l) => l.jobs.map((j) => `${j.orderId}x${j.pieces}`).join(' ')).join(' | ');

test('an order moves between lines, within a line, and back to the waiting list', () => {
  expect(show(moveJob(queues, 4, 1, 2, 1, 50))).toBe('1x100 | 2x80 4x50 5x20');
  expect(show(moveJob(queues, 5, 2, 2, 0, 20))).toBe('1x100 4x50 | 5x20 2x80');
  expect(show(moveJob(queues, 5, 2, null, 0, 0))).toBe('1x100 4x50 | 2x80');
  expect(show(moveJob(queues, 6, null, 1, 9, 30))).toBe('1x100 4x50 6x30 | 2x80 5x20');
});

test('pieces of one order join up on a line and none get lost', () => {
  const split = moveJob(queues, 4, null, 2, 9, 25);
  expect(show(moveJob(split, 4, 1, 2, 0, 50))).toBe('1x100 | 2x80 5x20 4x75');
});
