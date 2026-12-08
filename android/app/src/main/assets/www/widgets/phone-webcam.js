import { API, PANEL_HEADERS, h, haptic, icon, t, toast, tp } from '../main.js';
import { W } from '../registry.js';

const statusText = {
  unavailable: 'Phone webcam is unavailable',
  disabled: 'Enable Phone webcam in desktop settings',
  ready: 'Ready to use over USB',
  'ready-wifi': 'Ready to use over Wi-Fi ADB',
  starting: 'Connecting to the phone camera…',
  streaming: 'Phone camera active',
  stopping: 'Stopping the phone camera…',
  'usb-required': 'Connect this phone with a USB data cable',
  'adb-link-required': 'Connect this phone over USB or Wi-Fi ADB',
  'control-required': 'Allow webcam control in the layout editor',
  'unsupported-platform': 'Phone webcam requires the Windows agent',
  'android-too-old': 'Phone webcam requires Android 12 or later',
  'adb-required': 'Configure ADB in desktop settings',
  occupied: 'Another phone is using the webcam',
  'no-frames': 'No video received. Check the USB cable and try again.',
  'camera-unavailable': 'Check the selected lens and close other camera apps',
  'camera-mode-unavailable': 'Choose a supported lens and video mode in desktop settings',
  'capture-failed': 'Camera failed. Check the USB connection and camera mode.',
};

W['phone-webcam'] = {
  needs: ['tick'],
  create(box, { o, page, w }) {
    box.classList.add('control-deck', 'webcam-deck');
    box.setAttribute('role', 'group');
    box.setAttribute('aria-label', o.title || tp('Phone webcam'));
    const status = h('div', 'sr-only');
    status.setAttribute('aria-live', 'polite');
    const button = h('button', 'deck-button webcam-power');
    const flip = h('button', 'deck-button');
    button.append(icon('video'), icon('video-off'));
    flip.append(icon('camera-switch'));
    flip.type = 'button';
    button.type = 'button';
    box.append(button, flip, status);
    const endpoint = API + '/phone-webcam';
    const widget = '?widget=' + encodeURIComponent(page.id + '/' + w.id);
    let state = {};
    let pending = null;
    let alive = true;
    let chosenFacing;

    function render() {
      const label = state.state === 'ready' && state.transport === 'wifi' ? 'ready-wifi' : state.state;
      const message = tp(statusText[state.reason || label] || statusText.unavailable);
      if (status.textContent !== message) status.textContent = message;
      const active = state.canStop || state.state === 'stopping';
      const canStart = state.canStart && o.control === true;
      const facing = (active ? state.facing : chosenFacing || state.facing);
      const busy = Boolean(pending?.action);
      button.dataset.active = String(!!active);
      button.dataset.streaming = String(state.state === 'streaming');
      const powerLabel = tp(active ? 'Stop webcam' : 'Start webcam');
      button.setAttribute('aria-label', powerLabel);
      button.title = powerLabel + ' · ' + message;
      button.disabled = busy || !(state.canStop || canStart);
      const flipLabel = tp('Switch camera');
      flip.title = facing ? flipLabel + ' · ' + t('s.phoneWebcam.' + facing) : flipLabel;
      flip.setAttribute('aria-label', flip.title);
      flip.disabled = busy || o.control !== true || !(state.canFlip || (canStart && facing));
    }

    async function request(action) {
      if (!alive || document.hidden || !box.isConnected || !box.getClientRects().length) return;
      if (pending && (pending.action || !action)) return;
      // A button press supersedes a status poll. Polling leaves the controls available.
      pending?.controller.abort();
      const controller = new AbortController();
      pending = { action, controller };
      if (action) render();
      const timeout = action === '/stop' || action === '/flip' ? 24000 : 4000;
      const timer = setTimeout(() => controller.abort(), timeout);
      try {
        const lens = action === '/start' && chosenFacing ? '&facing=' + chosenFacing : '';
        const response = await fetch(endpoint + action + widget + lens, {
          method: action ? 'POST' : 'GET',
          headers: { ...PANEL_HEADERS, 'X-PhoneBox-Timeout': String(timeout) },
          cache: 'no-store',
          signal: controller.signal,
        });
        const next = await response.json().catch(() => response.status === 403 ? { reason: 'usb-required' } : {});
        if (!alive || pending?.controller !== controller) return;
        if (next.reason && (action || (next.state === 'error' && next.reason !== state.reason)))
          toast(tp(statusText[next.reason] || statusText.unavailable), 'err');
        if (action === '/flip' && response.ok && next.canStop && next.facing) chosenFacing = next.facing;
        state = next;
      } catch (_) {
        if (!alive || pending?.controller !== controller) return;
        if (action) toast(tp('The computer did not answer'), 'err');
        state = {};
      } finally {
        clearTimeout(timer);
        if (pending?.controller === controller) {
          pending = null;
          if (alive) render();
        }
      }
    }

    button.onclick = () => { haptic(); return request(state.canStop ? '/stop' : '/start'); };
    flip.onclick = () => {
      haptic();
      if (state.canFlip) return request('/flip');
      chosenFacing = (chosenFacing || state.facing) === 'front' ? 'back' : 'front';
      render();
    };
    render();
    return {
      update() { return request(''); },
      destroy() { alive = false; pending?.controller.abort(); },
    };
  },
};
