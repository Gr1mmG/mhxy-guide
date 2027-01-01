const shownKey = 'mhxy-guide.opening-shown';

export function bindWindowMotion(bridge) {
  const overlay = document.querySelector('#window-motion');
  const skip = document.querySelector('#skip-window-motion');
  const reader = document.querySelector('#reader');
  const workspace = reader.parentElement;
  const header = document.querySelector('.topbar');
  const dialog = document.querySelector('#image-dialog');
  const reducedMotion = matchMedia('(prefers-reduced-motion: reduce)');

  let phase = null;
  let timer;
  let closeTimer;
  let previousFocus;

  function setPhase(next) {
    phase = next;
    overlay.dataset.phase = next;
    skip.hidden = next === 'closing';
  }

  function show(next) {
    if (overlay.hidden) previousFocus = document.activeElement;
    setPhase(next);
    overlay.hidden = false;
    workspace.inert = header.inert = true;
  }

  function finish() {
    clearTimeout(timer);
    clearTimeout(closeTimer);
    if (phase === 'closing') {
      bridge.finishExit();
      return;
    }
    if (!phase) return;
    const skipFocused = document.activeElement === skip;
    phase = null;
    delete overlay.dataset.phase;
    overlay.hidden = true;
    workspace.inert = header.inert = false;
    if (skipFocused) {
      if (previousFocus instanceof HTMLElement && previousFocus !== document.body && previousFocus.isConnected) {
        previousFocus.focus({ preventScroll: true });
      } else {
        reader.focus({ preventScroll: true });
      }
    }
  }

  function finishOnCover(event) {
    if (!event.target.classList.contains('motion-cover-right')) return;
    if (event.animationName === 'motion-reveal' || event.animationName === 'motion-close') finish();
  }

  overlay.addEventListener('animationend', finishOnCover);
  skip.addEventListener('click', finish);
  window.addEventListener('keydown', event => {
    if (!phase || event.key !== 'Escape') return;
    event.preventDefault();
    event.stopImmediatePropagation();
    finish();
  }, true);

  bridge.onExit(() => {
    if (phase === 'closing') return;
    if (reducedMotion.matches || phase === 'opening' || phase === 'revealing' || dialog.open) {
      bridge.finishExit();
      return;
    }
    show('closing');
    closeTimer = setTimeout(finish, 270);
  });

  const updateMotionPreference = () => {
    if (reducedMotion.matches && phase) finish();
    bridge.setReady(!reducedMotion.matches);
  };
  reducedMotion.addEventListener('change', updateMotionPreference);

  try {
    if (!sessionStorage.getItem(shownKey) && !reducedMotion.matches) {
      sessionStorage.setItem(shownKey, '1');
      show('opening');
      timer = setTimeout(() => {
        setPhase('revealing');
        closeTimer = setTimeout(finish, 340);
      }, 245);
    }
  } catch {
    // This decoration never gates opening the reader if storage is unavailable.
  }
  updateMotionPreference();
}
