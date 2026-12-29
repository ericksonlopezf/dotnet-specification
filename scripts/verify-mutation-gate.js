// Copyright © Erickson Lopez. MIT License.
const fs = require('fs');
const path = require('path');

const MAX_REPORT_AGE_DAYS = 7;

/**
 * Loads threshold configuration from stryker-config.json (Single Source of Truth).
 * @param {string} rootDir
 * @returns {{ high: number, low: number, break: number }}
 */
function loadThresholds(rootDir = process.cwd()) {
  try {
    const configPath = path.join(rootDir, 'stryker-config.json');
    if (fs.existsSync(configPath)) {
      const config = JSON.parse(fs.readFileSync(configPath, 'utf8'));
      const thresholds = config['stryker-config']?.thresholds || config.thresholds || {};
      return {
        high: thresholds.high ?? 100,
        low: thresholds.low ?? 98,
        break: thresholds.break ?? 95,
      };
    }
  } catch (err) {
    console.warn(`[WARN] Could not load stryker-config.json, using defaults (100/98/95): ${err.message}`);
  }
  return { high: 100, low: 98, break: 95 };
}

/**
 * Parses mutation score from status description string.
 * @param {string} description
 * @returns {number|null}
 */
function parseScoreFromDescription(description) {
  if (!description) return null;
  const match = /(\d+(?:\.\d+)?)\s*%/.exec(description);
  return match ? Number.parseFloat(match[1]) : null;
}

/**
 * Evaluates a mutation score against thresholds.
 * @param {number} score
 * @param {{ high: number, low: number, break: number }} thresholds
 * @returns {{ status: string, passedBreak: boolean }}
 */
function evaluateScore(score, thresholds) {
  const passedBreak = score >= thresholds.break;
  let status = '❌ FAILED';
  if (score >= thresholds.high) {
    status = '✅ HIGH';
  } else if (score >= thresholds.low) {
    status = '🟡 LOW';
  } else if (score >= thresholds.break) {
    status = '🟠 WARNING';
  }
  return { status, passedBreak };
}

function findStrykerStatus(statuses) {
  return (statuses || []).find(
    s =>
      s.context === 'mutation-testing/stryker' ||
      s.context === 'stryker/mutation-score' ||
      s.context === 'stryker/mutation-gate'
  );
}

/**
 * Verifies whether a fresh, valid Stryker mutation test result exists for release gating.
 * Supports two modes:
 *   - 'evaluate': outputs needs_stryker='true'|'false' without failing the step
 *   - 'enforce' (default): fails closed via core.setFailed() and throws when any invariant is violated
 *
 * @param {{ github: any, context: any, core: any, mode?: 'evaluate' | 'enforce' }} params
 */
async function verifyMutationGate({ github, context, core, mode }) {
  const effectiveMode = mode || process.env.STRYKER_GATE_MODE || 'enforce';
  const owner = context.repo.owner;
  const repo = context.repo.repo;
  const targetSha = process.env.TARGET_SHA || context.sha;
  const thresholds = loadThresholds();

  console.log(`============================================================`);
  console.log(`  STRYKER MUTATION TESTING RELEASE GATE VERIFIER`);
  console.log(`============================================================`);
  console.log(`Repository      : ${owner}/${repo}`);
  console.log(`Target Commit   : ${targetSha}`);
  console.log(`Gate Mode       : ${effectiveMode}`);
  console.log(`Max Report Age  : ${MAX_REPORT_AGE_DAYS} days`);
  console.log(`Thresholds      : High: ≥${thresholds.high}%, Low: ≥${thresholds.low}%, Break: ≥${thresholds.break}%`);
  console.log(`============================================================\n`);

  const skipGate =
    process.env.SKIP_MUTATION_GATE === 'true' ||
    context.payload?.inputs?.skip_mutation_gate === true ||
    context.payload?.inputs?.skip_mutation_gate === 'true';

  if (skipGate) {
    console.log(`⚠️ STRYKER GATE BYPASS: skip_mutation_gate parameter is enabled. Quality gate bypassed.`);
    if (core && typeof core.setOutput === 'function') {
      core.setOutput('needs_stryker', 'false');
      core.setOutput('can_proceed', 'true');
      core.setOutput('bypassed', 'true');
    }
    if (core && core.summary) {
      await core.summary
        .addRaw(`\n> [!WARNING]\n> Stryker Mutation Quality Gate bypassed via \`skip_mutation_gate\` parameter.\n`)
        .write();
    }
    return {
      passed: true,
      bypassed: true,
      needs_stryker: false,
      needsStryker: false,
      can_proceed: true,
      canProceed: true,
      reason: 'bypassed',
    };
  }

  let evaluatedCommit = null;
  let executionDate = null;
  let mutationScore = null;
  let statusState = null;
  let statusDescription = null;
  let runUrl = null;

  // 1a. Check direct commit status on targetSha first
  if (targetSha && github?.rest?.repos?.getCombinedStatusForRef) {
    try {
      const directResp = await github.rest.repos.getCombinedStatusForRef({
        owner,
        repo,
        ref: targetSha,
      });
      const directStatus = findStrykerStatus(directResp?.data?.statuses);
      if (directStatus) {
        evaluatedCommit = targetSha;
        statusState = directStatus.state;
        statusDescription = directStatus.description;
        executionDate = directStatus.updated_at || directStatus.created_at;
        runUrl = directStatus.target_url;
        mutationScore = parseScoreFromDescription(statusDescription);
      }
    } catch (err) {
      console.log(`[INFO] Could not query direct commit status for ${targetSha}: ${err.message}`);
    }
  }

  // 1b. If targetSha has no direct status, inspect recent commits on 'main'
  if (!evaluatedCommit && github?.rest?.repos?.listCommits && github?.rest?.repos?.getCombinedStatusForRef) {
    console.log(`[INFO] Searching recent commits on 'main' for Stryker mutation status...`);
    try {
      const commitsResp = await github.rest.repos.listCommits({
        owner,
        repo,
        sha: 'main',
        per_page: 20,
      });

      for (const commitObj of commitsResp.data || []) {
        const cSha = commitObj.sha;
        const cStatusResp = await github.rest.repos.getCombinedStatusForRef({
          owner,
          repo,
          ref: cSha,
        });

        const sStatus = findStrykerStatus(cStatusResp?.data?.statuses);
        if (sStatus) {
          evaluatedCommit = cSha;
          statusState = sStatus.state;
          statusDescription = sStatus.description;
          executionDate = sStatus.updated_at || sStatus.created_at || commitObj.commit?.committer?.date;
          runUrl = sStatus.target_url;
          mutationScore = parseScoreFromDescription(statusDescription);
          break;
        }
      }
    } catch (err) {
      console.log(`[INFO] Could not search commit history on main: ${err.message}`);
    }
  }

  // 2. Fallback to completed workflow runs of mutation-testing.yml strictly on main
  if (!evaluatedCommit && github?.rest?.actions?.listWorkflowRuns) {
    console.log(`[INFO] Searching completed workflow runs for 'mutation-testing.yml' strictly on 'main'...`);
    try {
      const runsResp = await github.rest.actions.listWorkflowRuns({
        owner,
        repo,
        workflow_id: 'mutation-testing.yml',
        branch: 'main',
        status: 'completed',
        per_page: 10,
      });

      const runs = runsResp?.data?.workflow_runs || [];
      const successfulRun = runs.find(r => r.conclusion === 'success');
      const selectedRun = successfulRun || runs[0];

      if (selectedRun) {
        evaluatedCommit = selectedRun.head_sha;
        statusState = selectedRun.conclusion === 'success' ? 'success' : 'failure';
        executionDate = selectedRun.updated_at || selectedRun.created_at;
        runUrl = selectedRun.html_url;
        mutationScore = selectedRun.conclusion === 'success' ? thresholds.break : 0.0;
      }
    } catch (err) {
      console.log(`[INFO] Could not fetch workflow runs on main: ${err.message}`);
    }
  }

  // ─── Evaluate the 4 Invariant Conditions ─────────────────────────────────
  let needsStryker = false;
  let reason = 'valid';
  let triggerReason = '';
  let reportAgeDays = null;
  let changedSrcFiles = [];

  // Condition 1: No prior Stryker run found
  if (!evaluatedCommit) {
    needsStryker = true;
    reason = 'no_evidence';
    triggerReason = "Condition 1 (Absence): No prior Stryker mutation testing run found on 'main'";
    console.log(`[INFO] 🔄 ${triggerReason}.`);
  }

  // Condition 2: Freshness Check - Max Report Age (7 Days TTL)
  if (!needsStryker) {
    if (!executionDate) {
      needsStryker = true;
      reason = 'expired';
      triggerReason = 'Condition 2 (Missing Timestamp): Stryker status lacks execution timestamp';
    } else {
      const execTimestamp = new Date(executionDate).getTime();
      if (Number.isNaN(execTimestamp)) {
        needsStryker = true;
        reason = 'expired';
        triggerReason = `Condition 2 (Invalid Timestamp): Could not parse execution timestamp '${executionDate}'`;
      } else {
        reportAgeDays = (Date.now() - execTimestamp) / (1000 * 60 * 60 * 24);
        if (reportAgeDays > MAX_REPORT_AGE_DAYS) {
          needsStryker = true;
          reason = 'expired';
          triggerReason = `Condition 2 (TTL Expiration): Stryker report is expired (${reportAgeDays.toFixed(1)} days old > ${MAX_REPORT_AGE_DAYS} days TTL)`;
          console.log(`[INFO] 🔄 ${triggerReason}.`);
        }
      }
    }
  }

  // Condition 3: Production / Test / Package Code Drift (fail-closed on compare error)
  if (!needsStryker && evaluatedCommit !== targetSha) {
    if (!github?.rest?.repos?.compareCommits) {
      needsStryker = true;
      reason = 'src_drift';
      triggerReason = `Condition 3 (Code Drift Unverifiable): Cannot compare ${evaluatedCommit}..${targetSha}`;
    } else {
      try {
        const compareResp = await github.rest.repos.compareCommits({
          owner,
          repo,
          base: evaluatedCommit,
          head: targetSha,
        });

        const files = compareResp?.data?.files || [];
        changedSrcFiles = files
          .map(f => f.filename)
          .filter(
            name =>
              name.startsWith('src/') ||
              name.startsWith('tests/') ||
              name === 'Directory.Packages.props' ||
              name.endsWith('.slnx') ||
              name.endsWith('.sln') ||
              name.startsWith('stryker')
          );

        if (changedSrcFiles.length > 0) {
          needsStryker = true;
          reason = 'src_drift';
          triggerReason = `Condition 3 (Code Drift): ${changedSrcFiles.length} file(s) modified in 'src/', 'tests/', or Stryker/package config since commit ${evaluatedCommit.substring(0, 7)}`;
          console.log(`[INFO] 🔄 ${triggerReason}.`);
        }
      } catch (err) {
        // Fail-closed when commit comparison fails
        needsStryker = true;
        reason = 'compare_error';
        triggerReason = `Condition 3 (Compare Failure - Fail Closed): Could not compare commits (${err.message})`;
        console.warn(`[WARN] ${triggerReason}`);
      }
    }
  }

  // Condition 4: Previous run failed break threshold or non-success state
  if (!needsStryker) {
    const scoreValue = mutationScore !== null ? mutationScore : (statusState === 'success' ? thresholds.break : 0.0);
    const evaluation = evaluateScore(scoreValue, thresholds);
    if (!evaluation.passedBreak || statusState !== 'success') {
      needsStryker = true;
      reason = 'below_break';
      triggerReason = `Condition 4 (Gate Failure): Stryker report achieved ${scoreValue}% (< break threshold ${thresholds.break}%) or state was '${statusState}'`;
      console.log(`[INFO] 🔄 ${triggerReason}.`);
    }
  }

  const canProceedWithoutRunning = !needsStryker;

  if (core && typeof core.setOutput === 'function') {
    core.setOutput('needs_stryker', String(needsStryker));
    core.setOutput('can_proceed', String(canProceedWithoutRunning));
    core.setOutput('evaluated_commit', evaluatedCommit || '');
    core.setOutput('execution_date', executionDate || '');
    core.setOutput('mutation_score', String(mutationScore ?? 0));
    core.setOutput('reason', reason);
  }

  if (core && core.summary) {
    let summary = '';
    if (needsStryker) {
      const actionText =
        effectiveMode === 'enforce'
          ? '❌ **Release blocked — fresh passing Stryker execution required**'
          : '🚀 **Executing Stryker Mutation Suite as prerequisite for release**';
      summary = `
## 🛡️ Stryker Mutation Quality Gate (${effectiveMode === 'enforce' ? 'Blocked' : 'Conditional Execution Triggered'})

| Audit Item | Value |
|---|---|
| **Target Commit** | \`${String(targetSha).substring(0, 7)}\` |
| **Last Evaluated Commit** | \`${evaluatedCommit ? evaluatedCommit.substring(0, 7) : 'None'}\` |
| **Trigger Reason** | 🔄 **${triggerReason}** |
| **Run URL** | ${runUrl || 'N/A'} |
| **Action** | ${actionText} |
`;
    } else {
      const scoreValue = mutationScore !== null ? mutationScore : thresholds.break;
      const evaluation = evaluateScore(scoreValue, thresholds);
      summary = `
## 🛡️ Stryker Mutation Quality Gate (Release Validation)

| Audit Item | Value |
|---|---|
| **Evaluated Commit SHA** | \`${evaluatedCommit.substring(0, 7)}\` |
| **Execution Date** | ${executionDate || 'N/A'} (${reportAgeDays !== null ? reportAgeDays.toFixed(1) + ' days ago' : 'recent'}) |
| **Max Report Age Limit** | $\\le ${MAX_REPORT_AGE_DAYS}$ days |
| **Code Drift** | ✅ Clean (Zero \`src/\` or \`tests/\` modifications since evaluation) |
| **Mutation Score** | **${scoreValue}%** (${evaluation.status}) |
| **Break Threshold** | $\\ge ${thresholds.break}\\%$ |
| **Gate Status** | ✅ **PASSED** |
`;
    }
    await core.summary.addRaw(summary).write();
  }

  if (effectiveMode === 'enforce' && needsStryker) {
    const failMessage = `Stryker Mutation Quality Gate failed in enforce mode: ${triggerReason}`;
    if (core && typeof core.setFailed === 'function') {
      core.setFailed(failMessage);
    }
    throw new Error(failMessage);
  }

  return {
    passed: canProceedWithoutRunning,
    needs_stryker: needsStryker,
    needsStryker,
    can_proceed: canProceedWithoutRunning,
    canProceed: canProceedWithoutRunning,
    evaluatedCommit,
    mutationScore,
    reason,
    triggerReason,
  };
}

module.exports = verifyMutationGate;
module.exports.verifyMutationGate = verifyMutationGate;
module.exports.loadThresholds = loadThresholds;
module.exports.parseScoreFromDescription = parseScoreFromDescription;
module.exports.evaluateScore = evaluateScore;
module.exports.MAX_REPORT_AGE_DAYS = MAX_REPORT_AGE_DAYS;
