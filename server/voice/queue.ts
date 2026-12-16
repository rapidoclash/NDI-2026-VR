// A push-based async queue: producers push, one consumer iterates with `for await`.

export type Queue<T> = { push(item: T): void; end(): void; readonly ended: boolean; iterable: AsyncIterable<T> };

export function queue<T>(): Queue<T> {
  const items: T[] = [];
  const waiting: ((result: IteratorResult<T>) => void)[] = [];
  let ended = false;
  return {
    push(item) {
      if (ended) return;
      const waiter = waiting.shift();
      if (waiter) waiter({ value: item, done: false });
      else items.push(item);
    },
    end() {
      ended = true;
      for (const waiter of waiting.splice(0)) waiter({ value: undefined, done: true });
    },
    get ended() {
      return ended;
    },
    iterable: {
      [Symbol.asyncIterator]: () => ({
        next: () =>
          new Promise<IteratorResult<T>>((resolve) => {
            if (items.length) resolve({ value: items.shift()!, done: false });
            else if (ended) resolve({ value: undefined, done: true });
            else waiting.push(resolve);
          }),
      }),
    },
  };
}
