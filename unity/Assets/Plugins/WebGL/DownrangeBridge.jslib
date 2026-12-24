mergeInto(LibraryManager.library, {
  Downrange_OnTelemetry: function (jsonPtr) {
    if (typeof window !== "undefined" && typeof window.onDownrangeTelemetry === "function") {
      window.onDownrangeTelemetry(UTF8ToString(jsonPtr));
    }
  },

  Downrange_GetCanvasDpr: function () {
    if (typeof document !== "undefined") {
      var c = document.getElementById("unity-canvas");
      if (c && c.clientWidth > 0 && c.width > 0) {
        return c.width / c.clientWidth;
      }
    }
    if (typeof window !== "undefined" && window.devicePixelRatio > 0) {
      return window.devicePixelRatio;
    }
    return 1.0;
  },

  // Unity 6000.7 CoreModule references JS_SetInterval/JS_ClearInterval unconditionally,
  // while MainLoop.js gates them behind #if JSPI. Provide pure non-JSPI implementations
  // when compiling with -sJSPI=0 -sASYNCIFY=0 for iOS Safari compatibility.
  JS_SetInterval__deps: ["$getWasmTableEntry"],
  JS_SetInterval: function (cb, msecs, userData) {
    var fn = getWasmTableEntry(cb);
    return setInterval(function () {
      fn(userData);
    }, msecs);
  },

  JS_ClearInterval: function (id) {
    clearInterval(id);
  },

  // Unreferenced at runtime (OpenGLES3 WebGL 2 only), but referenced by prebuilt CoreModule WebGPU object code.
  wgpu_buffer_map_sync__sig: "iiidd",
  wgpu_buffer_map_sync: function (buffer, mode, offset, size) {
    return 0;
  }
});
