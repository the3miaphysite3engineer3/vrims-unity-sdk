(function () {
  'use strict';
  var host = document.getElementById('vrims-replay');
  if (!host || new URLSearchParams(location.search).get('ghost') !== '1') return;
  host.hidden = false;
  var instance = null;
  var scrubbing = false;
  var viewDrag = false, pointer = null;
  var canvas = document.getElementById('unity-canvas');
  var state = { ready: false, playing: false, visible: true, speed: 1, time: 0, duration: 0 };
  var controls = host.querySelector('fieldset');
  var play = document.getElementById('replay-play');
  var hide = document.getElementById('replay-hide');
  var range = document.getElementById('replay-position');
  var speed = document.getElementById('replay-speed');
  var output = document.getElementById('replay-time');
  var status = document.getElementById('replay-status');
  var step = document.getElementById('replay-step');

  // Register before Unity's keyboard listeners. Native browser controls keep
  // their default keys without also advancing or moving the exercise.
  ['keydown', 'keypress', 'keyup'].forEach(function (name) {
    window.addEventListener(name, function (event) {
      if (host.contains(event.target)) event.stopImmediatePropagation();
    }, true);
  });

  function time(value) {
    var seconds = Math.floor(Math.max(0, value));
    return Math.floor(seconds / 60) + ':' + String(seconds % 60).padStart(2, '0');
  }
  function render() {
    controls.disabled = !instance || !state.ready;
    play.textContent = state.playing ? 'Pause' : 'Play';
    play.setAttribute('aria-label', state.playing ? 'Pause replay' : 'Play replay');
    hide.textContent = state.visible ? 'Hide ghost' : 'Show ghost';
    hide.setAttribute('aria-pressed', String(state.visible));
    range.max = String(state.duration);
    if (!scrubbing) range.value = String(state.time);
    speed.value = String(state.speed);
    output.textContent = time(state.time) + ' / ' + time(state.duration);
    var nextStatus = state.ready ? (state.instruments === 'recorded' ? 'Recorded instruments and procedure progress' : state.instruments === 'not-recorded' ? 'Procedure milestones only: instrument movements were not recorded' : 'Recorded head and controller motion') :
      state.status === 'unavailable' ? 'No recorded motion is available for this practice.' : 'Loading recorded practice…';
    if (status.textContent !== nextStatus) status.textContent = nextStatus;
    var parts = (state.step || '').split(' — ');
    var kind = parts.shift().replace(/^native:/, '');
    var names = {
      session_started: 'Practice started', session_ended: 'Practice ended',
      action_started: 'Step started', action_completed: 'Step completed',
      action_undone: 'Step undone', progress: 'Progress saved', result: 'Result reported'
    };
    var caption = (names[kind] || kind.replace(/_/g, ' ')) + (parts.length ? ' — ' + parts.join(' — ') : '');
    if (step.textContent !== caption) step.textContent = caption;
  }
  function send(method, value) {
    if (!instance || !state.ready) return;
    instance.SendMessage('VRiMS ghost replay', method, String(value));
  }
  window.addEventListener('vrims-ghost-state', function (event) {
    var next = event.detail;
    if (!next || typeof next.ready !== 'boolean' ||
        !Number.isFinite(next.time) || !Number.isFinite(next.duration) || next.duration < 0 ||
        ![0.25, 0.5, 1, 2, 4].includes(next.speed)) return;
    state = {
      ready: next.ready, playing: next.playing === true, visible: next.visible === true,
      time: Math.max(0, Math.min(next.time, next.duration)), duration: next.duration,
      speed: next.speed, status: next.status, instruments: next.instruments, observerActive: next.observerActive === true, step: typeof next.step === 'string' ? next.step.slice(0, 300) : ''
    };
    render();
  });
  play.addEventListener('click', function () { send('SetReplayPlaying', state.playing ? '0' : '1'); });
  hide.addEventListener('click', function () { send('SetReplayVisible', state.visible ? '0' : '1'); });
  document.getElementById('replay-restart').addEventListener('click', function () { send('RestartReplay', ''); });
  document.getElementById('replay-recenter').addEventListener('click', function () { send('RecenterReplay', ''); });
  var viewMode = document.getElementById('replay-view-mode');
  function camera(mode, x, y) {
    if (!state.observerActive) return;
    send('ControlReplayCamera', JSON.stringify({mode:mode,x:x || 0,y:y || 0}));
  }
  viewMode.addEventListener('click', function () {
    viewDrag = !viewDrag; pointer = null;
    viewMode.setAttribute('aria-pressed', String(viewDrag));
    viewMode.textContent = viewDrag ? 'Disable view drag' : 'Enable view drag';
  });
  [['replay-view-left','orbit',-12,0],['replay-view-right','orbit',12,0],
   ['replay-view-pan-left','pan',-.12,0],['replay-view-pan-right','pan',.12,0],
   ['replay-view-up','pan',0,.12],['replay-view-down','pan',0,-.12],
   ['replay-zoom-in','zoom',.85,0],['replay-zoom-out','zoom',1.18,0],
   ['replay-view-reset','reset',0,0]].forEach(function (spec) {
    document.getElementById(spec[0]).addEventListener('click', function () { camera(spec[1],spec[2],spec[3]); });
  });
  if (canvas) {
    document.addEventListener('pointerdown', function (e) {
      if (!viewDrag || !state.ready || !state.observerActive || e.target !== canvas) return;
      pointer = {id:e.pointerId,x:e.clientX,y:e.clientY,pan:e.button === 2 || e.shiftKey};
      canvas.setPointerCapture(e.pointerId); e.preventDefault(); e.stopImmediatePropagation();
    }, true);
    document.addEventListener('pointermove', function (e) {
      if (!pointer || pointer.id !== e.pointerId) return;
      var dx = Math.max(-60,Math.min(60,e.clientX-pointer.x)), dy = Math.max(-60,Math.min(60,e.clientY-pointer.y));
      pointer.x=e.clientX; pointer.y=e.clientY;
      if (pointer.pan) camera('pan',-dx*.004,dy*.004); else camera('orbit',-dx*.25,dy*.25);
      e.preventDefault(); e.stopImmediatePropagation();
    }, true);
    ['pointerup','pointercancel'].forEach(function (name) { document.addEventListener(name,function(e) {
      if (!pointer || pointer.id !== e.pointerId) return;
      pointer = null; e.preventDefault(); e.stopImmediatePropagation();
    },true); });
    ['mousedown','mousemove','mouseup','contextmenu'].forEach(function(name) { document.addEventListener(name,function(e) {
      if (viewDrag && state.ready && state.observerActive && e.target === canvas) { e.preventDefault(); e.stopImmediatePropagation(); }
    },true); });
    document.addEventListener('wheel',function(e) {
      if (!viewDrag || !state.ready || !state.observerActive || e.target !== canvas) return;
      camera('zoom', e.deltaY < 0 ? .9 : 1.1, 0); e.preventDefault(); e.stopImmediatePropagation();
    },{capture:true,passive:false});
  }
  range.addEventListener('input', function () {
    var value = Number(range.value);
    if (Number.isFinite(value)) send('SeekReplay', Math.max(0, Math.min(value, state.duration)));
  });
  range.addEventListener('pointerdown', function () { scrubbing = true; });
  function releaseScrub() { scrubbing = false; render(); }
  window.addEventListener('pointerup', releaseScrub);
  window.addEventListener('pointercancel', releaseScrub);
  window.addEventListener('blur', releaseScrub);
  speed.addEventListener('change', function () {
    var value = Number(speed.value);
    if ([0.25, 0.5, 1, 2, 4].includes(value)) send('SetReplaySpeed', value);
  });
  window.VrimsReplayControls = {
    attach: function (unity) {
      instance = unity;
      render();
      instance.SendMessage('VRiMS ghost replay', 'RequestReplayState', '');
    }
  };
  render();
})();
