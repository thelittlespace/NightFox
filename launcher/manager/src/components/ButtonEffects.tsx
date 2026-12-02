// Leila press feedback; one bounded ripple per button, including the runtime dock.
import { useEffect } from "react";

export function ButtonEffects() {
  useEffect(() => {
    const active = new Map<HTMLButtonElement, { layer: HTMLElement; timer: ReturnType<typeof setTimeout> }>();
    function remove(button: HTMLButtonElement) {
      const current = active.get(button);
      if (!current) return;
      clearTimeout(current.timer); current.layer.remove(); active.delete(button);
    }
    function activate(event: PointerEvent | MouseEvent) {
      if (event.type === "click" && event.detail !== 0) return;
      if (event.type === "pointerdown" && (event as PointerEvent).button !== 0) return;
      const target = event.target instanceof Element ? event.target : null;
      const button = target?.closest<HTMLButtonElement>(".page button, .launcher-rail button, .cas-dialog button, .runtime-bar button, .title-tools button");
      if (!button || button.disabled || button.closest(".reduced,.motion-balanced,.runtime-busy,.motion-inactive") || matchMedia("(prefers-reduced-motion: reduce)").matches) return;
      const rect = button.getBoundingClientRect();
      if (!rect.width || !rect.height) return;
      remove(button);
      // Bound the entire workspace, not just each individual button.
      if(active.size>=6){const first=active.keys().next().value;if(first)remove(first);}
      const keyboard = event.type === "click";
      const layer = document.createElement("span"), wave = document.createElement("span");
      layer.className = "button-ripple-layer"; layer.setAttribute("aria-hidden", "true");
      wave.className = "button-ripple-wave";
      const size = Math.hypot(rect.width, rect.height) * 2;
      wave.style.cssText = "width:" + size + "px;height:" + size + "px;left:" + (keyboard ? rect.width / 2 : event.clientX - rect.left) + "px;top:" + (keyboard ? rect.height / 2 : event.clientY - rect.top) + "px";
      layer.append(wave); button.append(layer);
      const finish = () => { if (active.get(button)?.layer === layer) remove(button); };
      active.set(button, { layer, timer: setTimeout(finish, 750) });
      wave.addEventListener("animationend", finish, { once: true });
    }
    const clear=()=>[...active.keys()].forEach(remove);
    window.addEventListener("blur",clear);
    document.addEventListener("visibilitychange",clear);
    document.addEventListener("pointerdown", activate, true);
    document.addEventListener("click", activate, true);
    return () => {
      window.removeEventListener("blur",clear);
      document.removeEventListener("visibilitychange",clear);
      document.removeEventListener("pointerdown", activate, true);
      document.removeEventListener("click", activate, true);
      [...active.keys()].forEach(remove);
    };
  }, []);
  return null;
}
