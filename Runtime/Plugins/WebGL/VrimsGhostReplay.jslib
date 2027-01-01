mergeInto(LibraryManager.library, {
  VRIMS_SdkGhostState: function (json) {
    window.dispatchEvent(new CustomEvent('vrims-ghost-state', {
      detail: JSON.parse(UTF8ToString(json))
    }));
  },
  VRIMS_SdkImmersive: function () {
    var xr = Module['WebXR'];
    return xr && xr.xrSession && xr.xrSession.isInSession ? 1 : 0;
  }
});
