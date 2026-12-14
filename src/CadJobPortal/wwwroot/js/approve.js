// Approver page. The personal token lives after '#t=' in the link, so it's never sent
// to the server in the URL; we send it in a header instead.
(function () {
    const token = new URLSearchParams(location.hash.slice(1)).get('t');
    const $ = id => document.getElementById(id);

    let selectedId = null;
    let jobsById = {};

    function fatal(text) {
        $('app').hidden = true;
        $('fatal').hidden = false;
        $('fatal-text').textContent = text;
    }

    async function api(path, options = {}) {
        const res = await fetch(`/api/approver${path}`, {
            ...options,
            headers: { 'X-Approver-Token': token || '', 'Content-Type': 'application/json', ...(options.headers || {}) }
        });
        if (res.status === 401) {
            fatal('This link is invalid or has been replaced. Ask your department head for a new approval link.');
            throw new Error('unauthorized');
        }
        return res;
    }

    const fmtTime = iso => iso ? new Date(iso).toLocaleString() : '';
    const fmtSize = b => b > 1048576 ? (b / 1048576).toFixed(1) + ' MB' : Math.max(1, Math.round(b / 1024)) + ' KB';

    function jobCard(job, clickable) {
        const el = document.createElement('div');
        el.className = 'job' + (job.jobId === selectedId ? ' selected' : '');
        const top = document.createElement('div');
        top.className = 'top';
        const id = document.createElement('span');
        id.className = 'id';
        id.textContent = 'JOB ' + job.jobId;
        const tag = document.createElement('span');
        tag.className = 'tag ' + job.status;
        tag.textContent = job.status === 'Pending' ? job.targetEngine : job.status;
        top.append(id, tag);

        const file = document.createElement('div');
        file.className = 'file';
        file.textContent = job.filename;

        const meta = document.createElement('div');
        meta.className = 'meta';
        meta.textContent = clickable
            ? `Submitted ${fmtTime(job.submittedUtc)} · ${fmtSize(job.sizeBytes)}`
            : `${job.decidedBy || ''} · ${fmtTime(job.decidedUtc)}${job.decisionNote ? ' · "' + job.decisionNote + '"' : ''}`;

        el.append(top, file, meta);
        if (clickable) el.addEventListener('click', () => select(job.jobId));
        return el;
    }

    async function refresh() {
        let data;
        try {
            data = await (await api('/jobs')).json();
        } catch { return; }

        jobsById = {};
        data.pending.forEach(j => jobsById[j.jobId] = j);

        // The selected job was decided (maybe by the backup approver): clear the detail pane
        if (selectedId && !jobsById[selectedId]) {
            selectedId = null;
            $('detail-body').hidden = true;
            $('detail-empty').hidden = false;
        }

        const pending = $('pending');
        pending.replaceChildren(...data.pending.map(j => jobCard(j, true)));
        if (!data.pending.length) pending.innerHTML = '<div class="empty">Nothing waiting. New jobs show up here automatically.</div>';

        const recent = $('recent-list');
        recent.replaceChildren(...data.recent.map(j => jobCard(j, false)));
        if (!data.recent.length) recent.innerHTML = '<div class="empty">No decisions yet.</div>';
    }

    function select(jobId) {
        selectedId = jobId;
        const job = jobsById[jobId];
        $('detail-empty').hidden = true;
        $('detail-body').hidden = false;
        $('d-file').textContent = job.filename;
        $('d-meta').textContent = `Job ${job.jobId} · ${job.targetEngine} · ${fmtSize(job.sizeBytes)} · submitted ${fmtTime(job.submittedUtc)}`;
        $('note').value = '';
        $('msg').textContent = '';
        setBusy(false);
        document.querySelectorAll('.job').forEach(el => el.classList.toggle('selected', el.textContent.includes('JOB ' + jobId)));
        showPreview(job);
    }

    async function fetchFile(job) {
        const res = await api(`/jobs/${encodeURIComponent(job.jobId)}/file`);
        if (!res.ok) throw new Error('download failed');
        return res.arrayBuffer();
    }

    // ---------- 3D preview (STL only) ----------
    let renderer, animId;
    async function showPreview(job) {
        const box = $('viewer');
        if (animId) cancelAnimationFrame(animId);
        if (renderer) { renderer.dispose(); renderer = null; }
        box.textContent = 'No 3D preview for this file type.';

        if (!job.filename.toLowerCase().endsWith('.stl') || !window.THREE || !THREE.STLLoader) return;
        box.textContent = 'Loading preview...';

        try {
            const buffer = await fetchFile(job);
            if (selectedId !== job.jobId) return;

            const geometry = new THREE.STLLoader().parse(buffer);
            geometry.computeBoundingSphere();
            geometry.center();
            const r = geometry.boundingSphere.radius || 1;

            const scene = new THREE.Scene();
            scene.background = new THREE.Color(0x121214);
            scene.add(new THREE.AmbientLight(0xffffff, 0.5));
            const light = new THREE.DirectionalLight(0xffffff, 0.8);
            light.position.set(1, 1, 1);
            scene.add(light);
            scene.add(new THREE.Mesh(geometry, new THREE.MeshStandardMaterial({ color: 0x9575CD, metalness: 0.2, roughness: 0.5 })));

            const camera = new THREE.PerspectiveCamera(45, box.clientWidth / box.clientHeight, r / 100, r * 100);
            camera.position.set(r * 1.8, r * 1.4, r * 1.8);

            renderer = new THREE.WebGLRenderer({ antialias: true });
            renderer.setSize(box.clientWidth, box.clientHeight);
            box.replaceChildren(renderer.domElement);

            const controls = new THREE.OrbitControls(camera, renderer.domElement);
            const loop = () => { controls.update(); renderer.render(scene, camera); animId = requestAnimationFrame(loop); };
            loop();
        } catch {
            box.textContent = 'Preview unavailable. Use Download file instead.';
        }
    }

    // ---------- Decisions ----------
    function setBusy(busy) {
        $('btn-approve').disabled = busy;
        $('btn-reject').disabled = busy;
    }

    async function decide(approve) {
        if (!selectedId) return;
        if (!approve && !$('note').value.trim() && !confirm('Reject without a note?')) return;

        setBusy(true);
        const msg = $('msg');
        msg.style.color = 'var(--muted)';
        msg.textContent = approve ? 'Approving...' : 'Rejecting...';

        try {
            const res = await api(`/jobs/${encodeURIComponent(selectedId)}/${approve ? 'approve' : 'reject'}`, {
                method: 'POST',
                body: JSON.stringify({ note: $('note').value })
            });
            const body = await res.json().catch(() => ({}));
            msg.style.color = res.ok ? 'var(--ok)' : 'var(--bad)';
            msg.textContent = body.message || body.error || (res.ok ? 'Done.' : 'Something went wrong.');
            await refresh();
        } catch {
            msg.style.color = 'var(--bad)';
            msg.textContent = 'Could not reach the server. Check that the portal is running.';
            setBusy(false);
        }
    }

    $('btn-approve').addEventListener('click', () => decide(true));
    $('btn-reject').addEventListener('click', () => decide(false));
    $('btn-download').addEventListener('click', async e => {
        e.preventDefault();
        const job = jobsById[selectedId];
        if (!job) return;
        try {
            const url = URL.createObjectURL(new Blob([await fetchFile(job)]));
            const a = Object.assign(document.createElement('a'), { href: url, download: job.filename });
            a.click();
            setTimeout(() => URL.revokeObjectURL(url), 5000);
        } catch { $('msg').textContent = 'Download failed.'; }
    });

    // ---------- Start ----------
    (async function init() {
        if (!token) {
            fatal('This page needs your personal approval link. Ask your department head to send it to you.');
            return;
        }
        try {
            const res = await api('/me');
            const me = await res.json();
            $('who').textContent = `${me.name} · ${me.role}`;
            $('app').hidden = false;
            await refresh();
            setInterval(refresh, 15000);
        } catch (err) {
            if (err.message !== 'unauthorized') fatal('Could not reach the server. Check that the portal is running on the host PC.');
        }
    })();
})();
