// Runs in the Ledger's Azure sign-in popup (ledger-signin.html): passes Microsoft's answer to the Ledger tab.
(function () {
    'use strict';
    if (!window.msalRedirectBridge) return;
    window.msalRedirectBridge.broadcastResponseToMainFrame().catch(function () {
        document.body.textContent = 'Azure sign-in did not finish. Close this window and try again from the Ledger.';
    });
})();
