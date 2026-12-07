const rows = document.getElementById("rows");
const filter = document.getElementById("filter");
const pause = document.getElementById("pause");
const live = document.getElementById("live");
let paused = false;

function applyFilter() {
    const words = filter.value.trim().toLowerCase();
    for (const row of rows.rows) row.hidden = words !== "" && !row.textContent.toLowerCase().includes(words);
}

async function refresh() {
    try {
        if (!paused) {
            const response = await fetch("/Activity?handler=Rows");
            if (response.ok) {
                rows.innerHTML = await response.text();
                formatTimes(rows);
                applyFilter();
            }
        }
    } finally {
        setTimeout(refresh, 2000);
    }
}

filter.addEventListener("input", applyFilter);
pause.addEventListener("click", () => {
    paused = !paused;
    pause.textContent = paused ? "استئناف التحديث" : "إيقاف التحديث";
    live.textContent = paused ? "متوقف" : "مباشر";
    live.classList.toggle("off", paused);
});
setTimeout(refresh, 2000);
