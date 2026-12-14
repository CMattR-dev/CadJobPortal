const BACKEND_URL = window.location.origin; // Same server that served this page (works from other PCs too)

document.addEventListener("DOMContentLoaded", function () {
    initFormSubmitHandler();
    initThreeJsViewer();
});

// -------------------------------------------------------------------------
// 1. FORM SUBMISSION HANDLER (Pushes jobs into ServerJobManager queue)
// -------------------------------------------------------------------------
function initFormSubmitHandler() {
    const uploadForm = document.getElementById('upload-form');
    const fileInput = document.getElementById('cadFile');
    const btnSubmit = document.getElementById('btnSubmit');
    const statusMsg = document.getElementById('status-msg');

    if (!uploadForm) return;

    uploadForm.addEventListener('submit', async function (e) {
        e.preventDefault();

        if (!fileInput || !fileInput.files.length) {
            alert("Please select a file to submit.");
            return;
        }

        const file = fileInput.files[0];
        const formData = new FormData();
        formData.append("file", file);

        btnSubmit.disabled = true;
        statusMsg.style.color = "#FFC107";
        statusMsg.textContent = "Status: Submitting job payload to ASP.NET backend...";

        try {
            // Target the ASP.NET AutomationController endpoint explicitly
            const response = await fetch(`${BACKEND_URL}/api/automation/run-automation`, {
                method: 'POST',
                body: formData
            });

            if (response.ok) {
                const result = await response.json();
                statusMsg.style.color = "#4CAF50";
                statusMsg.textContent = `Status: Success! Job [${result.job_id}] queued for Manager Approval.`;
                uploadForm.reset();
            } else {
                // Show the server's reason (unsupported file type, queue full, too many uploads...)
                const body = await response.json().catch(() => ({}));
                statusMsg.style.color = "#F44336";
                statusMsg.textContent = `Status: ${body.error || (response.status === 429 ? "Too many uploads from this computer. Wait a minute and try again." : "Server rejected job submission.")}`;
            }
        } catch (error) {
            console.error("Submission Error:", error);
            statusMsg.style.color = "#F44336";
            statusMsg.textContent = "Status: Connection error reaching ASP.NET server.";
        } finally {
            btnSubmit.disabled = false;
        }
    });
}

// -------------------------------------------------------------------------
// 2. THREE.JS 3D PREVIEW ENGINE (Hardware Accelerated WebGL)
// -------------------------------------------------------------------------
let scene, camera, renderer, controls;

function initThreeJsViewer() {
    const container = document.getElementById('viewer-container');
    if (!container) return;

    // Initialize Scene
    scene = new THREE.Scene();
    scene.background = new THREE.Color(0x1E1E1E);

    // Initialize Camera
    camera = new THREE.PerspectiveCamera(45, window.innerWidth / window.innerHeight, 0.1, 1000);
    camera.position.set(150, 150, 150);

    // Initialize WebGL Renderer
    renderer = new THREE.WebGLRenderer({ antialias: true });
    renderer.setSize(window.innerWidth, window.innerHeight);
    renderer.setPixelRatio(window.devicePixelRatio);
    container.appendChild(renderer.domElement);

    // Mouse Orbit Controls
    controls = new THREE.OrbitControls(camera, renderer.domElement);
    controls.enableDamping = true;
    controls.dampingFactor = 0.05;

    // Lighting (Matching WPF Helix Viewport lighting)
    const ambientLight = new THREE.AmbientLight(0xffffff, 0.6);
    scene.add(ambientLight);

    const dirLight = new THREE.DirectionalLight(0xffffff, 0.8);
    dirLight.position.set(0, -1, -1).normalize();
    scene.add(dirLight);

    // Preview the STL the user picks, right in the browser (the file isn't sent anywhere until they submit)
    const fileInput = document.getElementById('cadFile');
    if (fileInput) fileInput.addEventListener('change', () => showLocalStl(fileInput.files[0]));

    window.addEventListener('resize', onWindowResize);
    animate();
}

let previewMesh = null;

function showLocalStl(file) {
    if (previewMesh) {
        scene.remove(previewMesh);
        previewMesh.geometry.dispose();
        previewMesh = null;
    }
    if (!file || !file.name.toLowerCase().endsWith('.stl') || !THREE.STLLoader) return;

    const reader = new FileReader();
    reader.onload = () => {
        try {
            const geometry = new THREE.STLLoader().parse(reader.result);
            geometry.computeBoundingSphere();
            geometry.center();
            const material = new THREE.MeshStandardMaterial({ color: 0x512BD4, roughness: 0.3, metalness: 0.2 });
            previewMesh = new THREE.Mesh(geometry, material);
            scene.add(previewMesh);

            // Frame the model whatever its size
            const r = geometry.boundingSphere.radius || 1;
            camera.near = r / 100;
            camera.far = r * 100;
            camera.position.set(r * 1.8, r * 1.4, r * 1.8);
            camera.updateProjectionMatrix();
            controls.target.set(0, 0, 0);
        } catch (err) {
            console.warn('Could not preview this STL file.', err);
        }
    };
    reader.readAsArrayBuffer(file);
}

function onWindowResize() {
    if (!camera || !renderer) return;
    camera.aspect = window.innerWidth / window.innerHeight;
    camera.updateProjectionMatrix();
    renderer.setSize(window.innerWidth, window.innerHeight);
}

function animate() {
    requestAnimationFrame(animate);
    if (controls) controls.update();
    if (renderer && scene && camera) renderer.render(scene, camera);
}