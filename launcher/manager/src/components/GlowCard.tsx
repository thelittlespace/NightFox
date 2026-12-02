// Leila pointer-following light, adapted to the Nebula Vice glass material.
import { useCallback, useRef, type CSSProperties, type PointerEvent, type ReactNode } from "react";

export function GlowCard({ children, className = "", beam = false, onClick }: { children: ReactNode; className?: string; beam?: boolean; onClick?: () => void }) {
  const ref = useRef<HTMLDivElement>(null);
  const move = useCallback((event: PointerEvent<HTMLDivElement>) => {
    const el = ref.current;
    if (!el || event.pointerType === "touch" || el.closest(".reduced,.runtime-busy")) return;
    const rect = el.getBoundingClientRect();
    el.style.setProperty("--gx", (event.clientX - rect.left) + "px");
    el.style.setProperty("--gy", (event.clientY - rect.top) + "px");
    el.dataset.highlight = "true";
  }, []);
  const leave = useCallback(() => {
    if (ref.current) ref.current.dataset.highlight = "false";
  }, []);
  return (
    <div ref={ref} className={"glow-card " + (onClick ? "clickable " : "") + className}
      style={{ "--gx": "50%", "--gy": "0%" } as CSSProperties}
      data-highlight="false" onPointerMove={move} onPointerLeave={leave} onPointerCancel={leave} onClick={onClick}>
      <div className="glow-card-edge" aria-hidden="true" />
      <div className="glow-card-light" aria-hidden="true" />
      {beam && <div className="glow-card-beam" aria-hidden="true"><span /></div>}
      <div className="glow-card-body">{children}</div>
    </div>
  );
}
