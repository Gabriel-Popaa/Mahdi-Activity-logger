const toggle = document.getElementById("toggle");
const statusText = document.getElementById("statustext");
const dot = document.querySelector(".dot");

function render(paused) {
  toggle.textContent = paused ? "Resume recording" : "Pause recording";
  toggle.className = paused ? "off" : "on";
  statusText.textContent = paused ? "Paused" : "Recording";
  dot.className = "dot " + (paused ? "stop" : "live");
}

chrome.storage.local.get(["paused"], (v) => render(!!v.paused));
toggle.addEventListener("click", () => {
  chrome.storage.local.get(["paused"], (v) => {
    const paused = !v.paused;
    chrome.storage.local.set({ paused });
    render(paused);
  });
});
