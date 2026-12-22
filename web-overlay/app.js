(function () {
  "use strict";

  var canvas = document.getElementById("unity-canvas");
  var loadingOverlay = document.getElementById("loading-overlay");
  var loadingStatus = document.getElementById("loading-status");
  var progressFill = document.getElementById("progress-fill");
  var errorBanner = document.getElementById("error-banner");
  var fullscreenBtn = document.getElementById("fullscreen-btn");

  function showError(msg) {
    errorBanner.textContent = msg;
    errorBanner.classList.remove("hidden");
    loadingOverlay.classList.add("hidden");
  }

  function showBanner(msg, type) {
    if (type === "error") {
      showError(msg);
    } else if (type === "warning") {
      console.warn("[DownRange WebGL]", msg);
    } else {
      console.log("[DownRange WebGL]", msg);
    }
  }

  var buildUrl = "/Build";
  var loaderUrl = buildUrl + "/downrange.loader.js";
  var config = {
    arguments: [],
    dataUrl: buildUrl + "/downrange.data.unityweb",
    frameworkUrl: buildUrl + "/downrange.framework.js.unityweb",
    codeUrl: buildUrl + "/downrange.wasm.unityweb",
    streamingAssetsUrl: "StreamingAssets",
    fullscreenElementID: "unity-fullscreen-container",
    companyName: "StackBAGG",
    productName: "DownRange3D",
    productVersion: "0.1.0",
    showBanner: showBanner
  };

  if (/iPhone|iPad|iPod|Android/i.test(navigator.userAgent)) {
    config.devicePixelRatio = Math.min(window.devicePixelRatio || 1, 1.5);
  }

  var script = document.createElement("script");
  script.src = loaderUrl;
  script.onload = function () {
    if (typeof createUnityInstance !== "function") {
      showError("Unity WebGL loader did not initialize properly.");
      return;
    }

    loadingStatus.textContent = "Downloading & compiling WebAssembly (~6.5 MB)...";
    createUnityInstance(canvas, config, function (progress) {
      var pct = Math.max(4, Math.min(100, Math.round(progress * 100)));
      progressFill.style.width = pct + "%";
      if (pct < 90) {
        loadingStatus.textContent = "Downloading ballistics engine (" + pct + "%)...";
      } else {
        loadingStatus.textContent = "Starting 3D range simulation...";
      }
    })
      .then(function (unityInstance) {
        loadingOverlay.classList.add("hidden");
        fullscreenBtn.disabled = false;
        fullscreenBtn.addEventListener("click", function () {
          unityInstance.SetFullscreen(1);
        });
      })
      .catch(function (err) {
        showError("Unable to start 3D WebGL simulation: " + String(err));
      });
  };
  script.onerror = function () {
    showError("Failed to load " + loaderUrl + ". Check your network connection and refresh.");
  };

  document.body.appendChild(script);
})();
