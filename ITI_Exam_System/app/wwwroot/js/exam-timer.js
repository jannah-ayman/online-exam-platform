// ITI Timed Exam Engine — Monotonic Countdown, Accessible Navigator, Per-Question Draft Sync, & Safe Auto-Submit
(function () {
    const form = document.getElementById('examSubmitForm');
    const countdownEl = document.getElementById('examCountdown');
    const counterEl = document.getElementById('answeredCounter');
    const flaggedCounterEl = document.getElementById('flaggedCounter');
    const ariaAlertEl = document.getElementById('timerAriaAlert');
    const topSubmitBtn = document.getElementById('manualSubmitBtn');
    const bottomSubmitBtn = document.getElementById('bottomSubmitBtn');
    const fontToggleBtn = document.getElementById('toggleFontSizeBtn');

    if (!form || !countdownEl) return;

    document.body.classList.add('exam-focus-mode');

    const remainingInit = Math.max(0, parseInt(form.getAttribute('data-remaining-seconds') || '0', 10));
    const storageKey = form.getAttribute('data-storage-key') || 'iti_exam_draft';
    const flagsKey = `${storageKey}_flags`;

    // Monotonic clock baseline: immune to user tampering with system wall-clock Date.now() (EX-11)
    const monotonicStartMs = performance.now();
    const draftExpiryWallMs = Date.now() + (remainingInit + 600) * 1000;

    let isSubmitting = false;
    let announcedFiveMin = false;
    let announcedTwoMin = false;
    let activeFilter = 'all';

    function loadDraftPayload(key) {
        try {
            const raw = localStorage.getItem(key);
            if (!raw) return {};
            const parsed = JSON.parse(raw);
            if (parsed && typeof parsed === 'object' && parsed._expiresAt) {
                if (Date.now() > parsed._expiresAt) {
                    localStorage.removeItem(key);
                    return {};
                }
                return parsed.answers || {};
            }
            return parsed && typeof parsed === 'object' ? parsed : {};
        } catch {
            return {};
        }
    }

    function saveDraftAnswer(qId, choiceVal) {
        try {
            // Merge per-question rather than overwriting whole object so two open tabs don't clobber each other (EX-07)
            const currentAnswers = loadDraftPayload(storageKey);
            currentAnswers[qId] = choiceVal;
            localStorage.setItem(storageKey, JSON.stringify({
                _expiresAt: draftExpiryWallMs,
                answers: currentAnswers
            }));
        } catch { }
    }

    function loadFlags() {
        try {
            const raw = localStorage.getItem(flagsKey);
            const arr = raw ? JSON.parse(raw) : [];
            return Array.isArray(arr) ? arr : [];
        } catch {
            return [];
        }
    }

    function saveFlags(setObj) {
        try { localStorage.setItem(flagsKey, JSON.stringify(Array.from(setObj))); } catch { }
    }

    const flaggedSet = new Set(loadFlags());

    function applyQuestionFilter(preserveActiveCard) {
        const activeCard = preserveActiveCard && document.activeElement
            ? document.activeElement.closest('.exam-question-card')
            : null;
        let focusDroppedFromCard = null;

        const cards = Array.from(form.querySelectorAll('.exam-question-card'));
        cards.forEach(card => {
            const qId = card.getAttribute('data-question-card');
            const isAnswered = !!card.querySelector('input[type="radio"]:checked');
            const isFlagged = flaggedSet.has(qId);

            let show = true;
            if (activeFilter === 'unanswered') show = !isAnswered;
            else if (activeFilter === 'flagged') show = isFlagged;

            if (!show && card === activeCard) {
                focusDroppedFromCard = card;
            }

            card.style.display = show ? '' : 'none';

            const pill = document.querySelector(`.q-pill[data-pill-for="${qId}"]`);
            if (pill) {
                pill.classList.toggle('pill-hidden', !show);
                if (!show) pill.setAttribute('tabindex', '-1');
                else pill.removeAttribute('tabindex');
            }
        });

        // UI-03 fix: Never let keyboard focus fall onto <body> when answering hides a filtered card
        if (focusDroppedFromCard) {
            const startIdx = cards.indexOf(focusDroppedFromCard);
            const nextVisible = cards.slice(startIdx + 1).find(c => c.style.display !== 'none')
                || cards.slice(0, startIdx).reverse().find(c => c.style.display !== 'none');
            if (nextVisible) {
                const targetInput = nextVisible.querySelector('input[type="radio"], button.flag-btn');
                if (targetInput) targetInput.focus();
            } else if (topSubmitBtn) {
                topSubmitBtn.focus();
            }
        }
    }

    function syncVisualState(changedQuestionId, changedChoiceValue, preserveFocus) {
        const answeredQuestions = new Set();

        form.querySelectorAll('.choice-option').forEach(lbl => lbl.classList.remove('selected'));
        form.querySelectorAll('input[type="radio"]:checked').forEach(radio => {
            const qId = radio.getAttribute('data-question-id');
            if (qId) answeredQuestions.add(qId);
            const label = radio.closest('.choice-option');
            if (label) label.classList.add('selected');
        });

        if (changedQuestionId && changedChoiceValue) {
            saveDraftAnswer(changedQuestionId, changedChoiceValue);
        }

        // UI-04 fix: Include Answered / Unanswered / Flagged status in each navigator pill's accessible name
        document.querySelectorAll('.q-pill[data-pill-for]').forEach(pill => {
            const qId = pill.getAttribute('data-pill-for');
            const qNum = pill.getAttribute('data-pill-num') || pill.textContent.trim();
            const isAns = answeredQuestions.has(qId);
            const isFlg = flaggedSet.has(qId);

            pill.classList.toggle('answered', isAns);
            pill.classList.toggle('flagged', isFlg);

            const statusParts = [isAns ? 'Answered' : 'Unanswered'];
            if (isFlg) statusParts.push('Flagged for review');
            pill.setAttribute('aria-label', `Question ${qNum}: ${statusParts.join(', ')}`);
        });

        form.querySelectorAll('.flag-btn[data-flag-for]').forEach(btn => {
            const qId = btn.getAttribute('data-flag-for');
            const flagged = flaggedSet.has(qId);
            btn.setAttribute('aria-pressed', flagged ? 'true' : 'false');
            btn.textContent = flagged ? 'Flagged for Review' : 'Flag for Review';
        });

        if (counterEl) counterEl.textContent = String(answeredQuestions.size);
        if (flaggedCounterEl) flaggedCounterEl.textContent = String(flaggedSet.size);

        saveFlags(flaggedSet);
        applyQuestionFilter(preserveFocus);
    }

    function restoreFromStorage() {
        const saved = loadDraftPayload(storageKey);
        Object.keys(saved).forEach(qId => {
            const choiceVal = saved[qId];
            const radio = form.querySelector(`input[type="radio"][data-question-id="${qId}"][value="${choiceVal}"]`);
            if (radio) radio.checked = true;
        });
        syncVisualState(null, null, false);
    }

    restoreFromStorage();

    // Sync across browser tabs if student accidentally opened two tabs (EX-07)
    window.addEventListener('storage', function (e) {
        if (e.key === storageKey || e.key === flagsKey) {
            flaggedSet.clear();
            loadFlags().forEach(f => flaggedSet.add(f));
            restoreFromStorage();
        }
    });

    form.addEventListener('change', function (e) {
        if (e.target && e.target.type === 'radio') {
            const qId = e.target.getAttribute('data-question-id');
            syncVisualState(qId, e.target.value, true);
        }
    });

    form.addEventListener('click', function (e) {
        const flagBtn = e.target.closest('.flag-btn[data-flag-for]');
        if (!flagBtn) return;
        const qId = flagBtn.getAttribute('data-flag-for');
        if (flaggedSet.has(qId)) flaggedSet.delete(qId);
        else flaggedSet.add(qId);
        syncVisualState(null, null, true);
    });

    // Question filter toolbar with aria-pressed states (UI-03)
    document.querySelectorAll('[data-q-filter]').forEach(btn => {
        btn.addEventListener('click', function () {
            activeFilter = btn.getAttribute('data-q-filter') || 'all';
            document.querySelectorAll('[data-q-filter]').forEach(b => {
                const isActive = b === btn;
                b.classList.toggle('btn-primary', isActive);
                b.classList.toggle('btn-outline', !isActive);
                b.setAttribute('aria-pressed', isActive ? 'true' : 'false');
            });
            applyQuestionFilter(false);
        });
    });

    // Reading font size toggle
    if (fontToggleBtn) {
        fontToggleBtn.addEventListener('click', function () {
            const large = form.classList.toggle('exam-paper-lg');
            fontToggleBtn.setAttribute('aria-pressed', large ? 'true' : 'false');
            fontToggleBtn.textContent = large ? 'Normal Text' : 'Large Text';
        });
    }

    function setSubmittingButtons(label) {
        [topSubmitBtn, bottomSubmitBtn].forEach(btn => {
            if (btn) {
                btn.disabled = true;
                btn.textContent = label;
            }
        });
    }

    // EX-06 fix: Do NOT delete localStorage draft before server confirms submission!
    // Draft is cleaned up automatically when the student lands on the confirmed Grades/Review page.
    function triggerAutoSubmit() {
        if (isSubmitting) return;
        isSubmitting = true;
        window.removeEventListener('beforeunload', onBeforeUnload);
        setSubmittingButtons('Time Expired — Submitting…');
        form.submit();
    }

    form.addEventListener('submit', function (e) {
        if (isSubmitting) {
            e.preventDefault();
            return;
        }

        const unansweredNums = [];
        form.querySelectorAll('.exam-question-card').forEach(card => {
            if (!card.querySelector('input[type="radio"]:checked')) {
                unansweredNums.push('Q' + card.getAttribute('data-question-number'));
            }
        });

        const flaggedCount = flaggedSet.size;
        const flagNote = flaggedCount > 0 ? ` You also have ${flaggedCount} question(s) flagged for review.` : '';
        const promptMsg = unansweredNums.length > 0
            ? `You still have ${unansweredNums.length} unanswered question(s) (${unansweredNums.slice(0, 8).join(', ')}${unansweredNums.length > 8 ? '…' : ''}).${flagNote} Submit your final answers anyway?`
            : `All questions are answered.${flagNote} Submit your final exam answers now? Answers cannot be changed after submission.`;

        if (!window.confirm(promptMsg)) {
            e.preventDefault();
            return;
        }

        isSubmitting = true;
        window.removeEventListener('beforeunload', onBeforeUnload);
        setSubmittingButtons('Submitting…');
    });

    function onBeforeUnload(e) {
        if (!isSubmitting) {
            e.preventDefault();
            e.returnValue = '';
        }
    }
    window.addEventListener('beforeunload', onBeforeUnload);

    function formatTime(totalSeconds) {
        const hrs = Math.floor(totalSeconds / 3600);
        const mins = Math.floor((totalSeconds % 3600) / 60);
        const secs = totalSeconds % 60;
        const pad = n => String(n).padStart(2, '0');
        return hrs > 0 ? `${pad(hrs)}:${pad(mins)}:${pad(secs)}` : `${pad(mins)}:${pad(secs)}`;
    }

    function computeRemainingSeconds() {
        const elapsedSeconds = (performance.now() - monotonicStartMs) / 1000;
        return Math.max(0, Math.ceil(remainingInit - elapsedSeconds));
    }

    function tick() {
        const left = computeRemainingSeconds();
        countdownEl.textContent = formatTime(left);

        if (left <= 300 && left > 120) {
            countdownEl.classList.add('timer-warning');
            if (!announcedFiveMin && ariaAlertEl) {
                announcedFiveMin = true;
                ariaAlertEl.textContent = 'Notice: Five minutes remaining in your exam.';
            }
        }

        if (left <= 120) {
            countdownEl.classList.remove('timer-warning');
            countdownEl.classList.add('timer-urgent');
            if (!announcedTwoMin && ariaAlertEl) {
                announcedTwoMin = true;
                ariaAlertEl.textContent = 'Urgent warning: Less than two minutes remaining in your exam.';
            }
        }

        if (left <= 0) {
            clearInterval(timerId);
            // Loaded with no time left means the last submit failed: pause so retries do not hammer the server
            setTimeout(triggerAutoSubmit, remainingInit === 0 ? 3000 : 0);
        }
    }

    // Immediate re-evaluation when returning from a backgrounded/sleeping tab (EX-11)
    document.addEventListener('visibilitychange', function () {
        if (!document.hidden) tick();
    });

    const timerId = setInterval(tick, 1000);
    tick();
})();
