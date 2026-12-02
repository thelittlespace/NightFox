// Leila particle/backdrop behavior adapted for NightFox, GPL-3.0-or-later.
// The original VIP coast is a local vector scene, split into depth layers.
import { useEffect, useRef } from "react";
import { approach, canAnimate, pointerUnit } from "../lib/motion";

type Star = { x: number; y: number; size: number; phase: number; speed: number; color: string };
const COLORS = ["#bd9aff", "#77dfec", "#ef91d1"] as const;

export function Backdrop({ enabled, busy }: { enabled: boolean; busy: boolean }) {
  const root = useRef<HTMLDivElement>(null);
  const sky = useRef<HTMLDivElement>(null);
  const foreground = useRef<HTMLDivElement>(null);
  const canvas = useRef<HTMLCanvasElement>(null);

  useEffect(() => {
    const element = root.current, far = sky.current, near = foreground.current, el = canvas.current;
    const ctx = el?.getContext("2d");
    if (!element || !far || !near || !el || !ctx) return;
    let width = 0, height = 0, frame = 0, last = 0, elapsed = 0;
    let focused = document.hasFocus();
    let stars: Star[] = [];
    let tx = 0, ty = 0, px = 0, py = 0, mouseX = -1, mouseY = -1;
    const allowed = () => canAnimate(enabled, busy, document.hidden, focused);

    function resetLayers() {
      far!.style.transform = "";
      near!.style.transform = "";
      px = py = tx = ty = 0;
      mouseX = mouseY = -1;
      ctx!.clearRect(0, 0, width, height);
    }
    function stop() {
      cancelAnimationFrame(frame);
      frame = 0;
      last = 0;
      element!.dataset.active = "false";
      resetLayers();
    }
    function draw(now: number) {
      frame = 0;
      if (!allowed()) { stop(); return; }
      if (last && now - last < 1000 / 30) { frame = requestAnimationFrame(draw); return; }
      const dt = last ? Math.min((now - last) / 1000, 0.08) : 0;
      last = now;
      elapsed += dt;
      px = approach(px, tx, dt, 6);
      py = approach(py, ty, dt, 6);
      // Palms move slightly more than the horizon. Neither layer covers controls.
      far!.style.transform = "translate3d(" + (px * 5).toFixed(2) + "px," + (py * 3).toFixed(2) + "px,0) scale(1.025)";
      near!.style.transform = "translate3d(" + (px * 13).toFixed(2) + "px," + (py * 7).toFixed(2) + "px,0) scale(1.04)";
      ctx!.clearRect(0, 0, width, height);
      for (const star of stars) {
        const x = ((star.x + Math.sin(elapsed * .17 + star.phase) * 6 + width) % width);
        const y = ((star.y - elapsed * star.speed) % height + height) % height;
        const alpha = .17 + (.5 + .5 * Math.sin(elapsed * .9 + star.phase)) * .34;
        ctx!.globalAlpha = alpha;
        ctx!.fillStyle = star.color;
        ctx!.beginPath(); ctx!.arc(x, y, star.size, 0, Math.PI * 2); ctx!.fill();
        if (mouseX >= 0) {
          const distance = Math.hypot(x - mouseX, y - mouseY);
          if (distance < 105) {
            ctx!.globalAlpha = (1 - distance / 105) * .12;
            ctx!.strokeStyle = star.color; ctx!.lineWidth = .65;
            ctx!.beginPath(); ctx!.moveTo(x, y); ctx!.lineTo(mouseX, mouseY); ctx!.stroke();
          }
        }
      }
      ctx!.globalAlpha = 1;
      frame = requestAnimationFrame(draw);
    }
    function start() {
      if (!allowed() || width < 1 || height < 1) { stop(); return; }
      element!.dataset.active = "true";
      if (!frame) { last = 0; frame = requestAnimationFrame(draw); }
    }
    function resize() {
      width = Math.max(0, element!.clientWidth);
      height = Math.max(0, element!.clientHeight);
      const ratio = Math.min(window.devicePixelRatio || 1, 1.5);
      el!.width = Math.round(width * ratio);
      el!.height = Math.round(height * ratio);
      ctx!.setTransform(ratio, 0, 0, ratio, 0, 0);
      const count = Math.min(42, Math.max(18, Math.floor(width * height / 35000)));
      stars = Array.from({ length: count }, (_, i) => ({
        x: Math.random() * width, y: Math.random() * height,
        size: .6 + Math.random() * 1.05, speed: 5 + Math.random() * 8,
        phase: Math.random() * Math.PI * 2, color: COLORS[i % COLORS.length],
      }));
      elapsed = 0;
      start();
    }
    function pointer(event: PointerEvent) {
      if (!allowed() || event.pointerType === "touch") return;
      const rect = element!.getBoundingClientRect();
      mouseX = event.clientX - rect.left; mouseY = event.clientY - rect.top;
      const target = pointerUnit(mouseX, mouseY, width, height);
      tx = target.x; ty = target.y;
    }
    function leave() { tx = ty = 0; mouseX = mouseY = -1; }
    function focus() { focused = true; start(); }
    function blur() { focused = false; stop(); }
    function visibility() { if (document.hidden) stop(); else { focused = document.hasFocus(); start(); } }

    const observer = new ResizeObserver(resize);
    observer.observe(element);
    window.addEventListener("pointermove", pointer, { passive: true });
    document.documentElement.addEventListener("pointerleave", leave);
    window.addEventListener("focus", focus);
    window.addEventListener("blur", blur);
    document.addEventListener("visibilitychange", visibility);
    resize();
    return () => {
      stop();
      observer.disconnect();
      window.removeEventListener("pointermove", pointer);
      document.documentElement.removeEventListener("pointerleave", leave);
      window.removeEventListener("focus", focus);
      window.removeEventListener("blur", blur);
      document.removeEventListener("visibilitychange", visibility);
    };
  }, [enabled, busy]);

  return (
    <div className="cosmos coast-scene" ref={root} aria-hidden="true" data-active="false">
      <div className="coast-sky" ref={sky} />
      <div className="coast-aurora" />
      <div className="coast-palms" ref={foreground} />
      <div className="coast-vignette" />
      <canvas className="coast-stars" ref={canvas} />
    </div>
  );
}
