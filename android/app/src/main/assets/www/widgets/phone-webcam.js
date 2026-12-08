import { API, PANEL_HEADERS, h, tp } from '../main.js';
import { W } from '../registry.js';

const statusText = {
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
    box.classList.add('control-deck');
    const status = h('div', 'deck-caption');
    status.setAttribute('aria-live', 'polite');
    const button = h('button', 'deck-button', tp('Start webcam'));
    button.type = 'button';
    button.disabled = true;
    box.append(h('div', 'w-title', o.title || tp('Phone webcam')), status, button);
    const endpoint = API + '/phone-webcam';
    const widget = '?widget=' + encodeURIComponent(page.id + '/' + w.id);
    let state = {};
    let busy = null;
    let alive = true;

    function render() {
      const label = state.state === 'ready' && state.transport === 'wifi' ? 'ready-wifi' : state.state;
      status.textContent = tp(statusText[state.reason || label] || 'Phone webcam is unavailable');
      button.textContent = tp(state.canStop ? 'Stop webcam' : 'Start webcam');
      button.disabled = Boolean(busy) || !(state.canStop || (state.canStart && o.control === true));
    }

    async function request(action) {
      if (!alive || busy || document.hidden || !box.isConnected || !box.getClientRects().length) return;
      const controller = new AbortController();
      busy = controller;
      render();
      const timeout = action === '/stop' ? 24000 : 4000;
      const timer = setTimeout(() => controller.abort(), timeout);
      try {
        const response = await fetch(endpoint + action + widget, {
          method: action ? 'POST' : 'GET',
          headers: { ...PANEL_HEADERS, 'X-PhoneBox-Timeout': String(timeout) },
          cache: 'no-store',
          signal: controller.signal,
        });
        state = await response.json().catch(() => response.status === 403 ? { reason: 'usb-required' } : {});
      } catch (_) {
        state = {};
      } finally {
        clearTimeout(timer);
        busy = null;
        if (alive) render();
      }
    }

    button.onclick = () => request(state.canStop ? '/stop' : '/start');
    render();
    return {
      update() { return request(''); },
      destroy() { alive = false; if (busy) busy.abort(); },
    };
  },
};
