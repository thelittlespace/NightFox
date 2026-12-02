/** Small, pure motion helpers shared by the coast, tilt and tests. */
export function clamp(value: number, min: number, max: number): number {
  return Math.min(max, Math.max(min, Number.isFinite(value) ? value : 0));
}

export function pointerUnit(x: number, y: number, width: number, height: number) {
  return {
    x: width > 0 ? clamp(x / width, 0, 1) * 2 - 1 : 0,
    y: height > 0 ? clamp(y / height, 0, 1) * 2 - 1 : 0,
  };
}

/** Time-based exponential easing: stable at 30, 60 or 120 Hz. */
export function approach(current: number, target: number, dt: number, speed = 7) {
  return current + (target - current) * (1 - Math.exp(-Math.max(0, speed) * clamp(dt, 0, 0.1)));
}

export function canAnimate(enabled: boolean, busy: boolean, hidden: boolean, focused: boolean) {
  return enabled && !busy && !hidden && focused;
}
