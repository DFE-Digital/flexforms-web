#!/usr/bin/env pwsh
<#
  .SYNOPSIS
    Posts a GitHub release's notes to a Microsoft Teams channel webhook.

  .DESCRIPTION
    Called by release.yml after a release candidate or production release is recorded.
    Uses the same Adaptive Card message shape as the Playwright Send-TeamsNotification.ps1,
    so it works with the same kind of Teams Workflows "post to channel" webhook.

      cut        -> first release candidate (rc.1) deployed to test
      update     -> later release candidate (rc.N, e.g. after a backport) deployed to test
      production -> vX.Y.Z deployed to production
      redeploy   -> an existing vX.Y.Z deployed to production again (re-run or rollback)

    Every card shows the release's full notes, i.e. all changes since the last production release.

  .NOTES
    Env vars:
      TEAMS_WEBHOOK_URL  Teams webhook. If empty the script logs a notice and exits 0.
      RELEASE_TAG        e.g. v2.4.0-rc.2 or v2.4.0
      RELEASE_EVENT      cut | update | production | redeploy
      TARGET_SHA         Commit that was deployed.
      GH_TOKEN           Token for the gh CLI (read access to releases is enough).
    Also reads the GitHub Actions defaults GITHUB_REPOSITORY, GITHUB_SERVER_URL, GITHUB_RUN_ID.
#>

$ErrorActionPreference = 'Stop'

$MaxNoteItems = 25
# Teams rejects messages over about 28 KB. Capping the notes at 20 KB of serialized UTF-8 JSON leaves
# room for the header, facts and buttons, whatever the notes contain (long lines, non-ASCII, escaping).
$MaxNoteBytes = 20000

function Invoke-Gh {
    $output = & gh @args
    if ($LASTEXITCODE -ne 0) {
        throw "gh $($args -join ' ') failed with exit code $LASTEXITCODE"
    }
    return ($output -join "`n")
}

function Get-EventDetails {
    param([string]$ReleaseEvent)

    switch ($ReleaseEvent) {
        'cut'        { return [pscustomobject]@{ Heading = 'Release candidate cut and deployed to Test'; Environment = 'Test'; Style = 'accent' } }
        'update'     { return [pscustomobject]@{ Heading = 'Release candidate updated on Test'; Environment = 'Test'; Style = 'accent' } }
        'production' { return [pscustomobject]@{ Heading = 'Released to Production'; Environment = 'Production'; Style = 'good' } }
        'redeploy'   { return [pscustomobject]@{ Heading = 'Redeployed to Production (re-run or rollback)'; Environment = 'Production'; Style = 'warning' } }
        default      { throw "Unknown RELEASE_EVENT '$ReleaseEvent'. Expected cut, update, production or redeploy." }
    }
}

function Format-NoteLine {
    param([string]$Line, [string]$RepoUrl)

    $escapedRepoUrl = [regex]::Escape($RepoUrl)
    # Long PR and compare URLs make the card hard to read; show them as short links.
    $Line = [regex]::Replace($Line, "(?<!\()$escapedRepoUrl/pull/(\d+)", { param($m) "[#$($m.Groups[1].Value)]($($m.Value))" })
    $Line = [regex]::Replace($Line, "(?<!\()$escapedRepoUrl/compare/(\S+)", { param($m) "[$($m.Groups[1].Value)]($($m.Value))" })
    return $Line
}

function ConvertTo-NoteBlocks {
    <#
      Turns GitHub-generated release notes markdown into Adaptive Card TextBlocks.
      Teams cards don't render markdown headings, so headings become bold text and
      bullets become one TextBlock each. Long notes are trimmed with a pointer to the release.
    #>
    param([string]$Markdown, [string]$RepoUrl)

    $blocks = [System.Collections.Generic.List[object]]::new()
    $Markdown = [regex]::Replace("$Markdown", '<!--.*?-->', '', 'Singleline')

    $items = 0
    $bytes = 0
    $truncated = $false

    foreach ($rawLine in ($Markdown -split "\r?\n")) {
        $line = $rawLine.Trim()
        if ($line -eq '') {
            continue
        }

        $line = Format-NoteLine -Line $line -RepoUrl $RepoUrl

        if ($line -match '^#{1,6}\s+(.*)$') {
            $block = [ordered]@{ type = 'TextBlock'; wrap = $true; text = "**$($Matches[1])**"; spacing = 'medium' }
        }
        elseif ($line -match '^[*-]\s+(.*)$') {
            if ($items -ge $MaxNoteItems) {
                $truncated = $true
                break
            }
            $items++
            $block = [ordered]@{ type = 'TextBlock'; wrap = $true; text = "• $($Matches[1])"; spacing = 'none' }
        }
        else {
            $block = [ordered]@{ type = 'TextBlock'; wrap = $true; text = $line; spacing = 'small' }
        }

        $size = [System.Text.Encoding]::UTF8.GetByteCount(($block | ConvertTo-Json -Compress))
        if ($bytes + $size -gt $MaxNoteBytes) {
            $truncated = $true
            break
        }
        $bytes += $size
        $blocks.Add($block)
    }

    if ($truncated) {
        $blocks.Add([ordered]@{ type = 'TextBlock'; wrap = $true; isSubtle = $true; spacing = 'small'; text = '*More changes not shown. See the full release notes.*' })
    }

    if ($blocks.Count -eq 0) {
        $blocks.Add([ordered]@{ type = 'TextBlock'; wrap = $true; isSubtle = $true; text = '*No pull requests found for this release.*' })
    }

    return $blocks
}

function New-TeamsMessage {
    param($Details, [string]$RepoName, [string]$Tag, [string]$Sha, $NoteBlocks, [string]$ReleaseUrl, [string]$RunUrl)

    $shortSha = if ($Sha.Length -ge 7) { $Sha.Substring(0, 7) } else { $Sha }

    $items = [System.Collections.Generic.List[object]]::new()
    $items.Add([ordered]@{ type = 'TextBlock'; wrap = $true; size = 'large'; weight = 'bolder'; text = "$RepoName $Tag" })
    $items.Add([ordered]@{ type = 'TextBlock'; wrap = $true; spacing = 'none'; text = $Details.Heading })
    $items.Add([ordered]@{
        type  = 'FactSet'
        facts = @(
            [ordered]@{ title = 'Repository:'; value = $RepoName }
            [ordered]@{ title = 'Version:'; value = $Tag }
            [ordered]@{ title = 'Environment:'; value = $Details.Environment }
            [ordered]@{ title = 'Commit:'; value = $shortSha }
        )
    })
    $items.Add([ordered]@{ type = 'TextBlock'; wrap = $true; weight = 'bolder'; spacing = 'medium'; text = 'Release notes' })
    foreach ($block in $NoteBlocks) {
        $items.Add($block)
    }

    return [ordered]@{
        type        = 'message'
        attachments = @(
            [ordered]@{
                contentType = 'application/vnd.microsoft.card.adaptive'
                contentUrl  = $null
                content     = [ordered]@{
                    '$schema' = 'https://adaptivecards.io/schemas/adaptive-card.json'
                    type      = 'AdaptiveCard'
                    version   = '1.2'
                    body      = @(
                        [ordered]@{ type = 'Container'; style = $Details.Style; items = $items }
                    )
                    actions   = @(
                        [ordered]@{ type = 'Action.OpenUrl'; title = 'Full release notes'; url = $ReleaseUrl }
                        [ordered]@{ type = 'Action.OpenUrl'; title = 'Workflow run'; url = $RunUrl }
                    )
                }
            }
        )
    }
}

try {
    if (-not $env:TEAMS_WEBHOOK_URL) {
        Write-Host '::notice ::TEAMS_RELEASE_WEBHOOK_URL is not set, so no Teams release notification was sent.'
        exit 0
    }

    $repo = $env:GITHUB_REPOSITORY
    $repoName = $repo.Split('/')[-1]
    $serverUrl = if ($env:GITHUB_SERVER_URL) { $env:GITHUB_SERVER_URL } else { 'https://github.com' }
    $repoUrl = "$serverUrl/$repo"
    $runUrl = "$repoUrl/actions/runs/$($env:GITHUB_RUN_ID)"
    $tag = $env:RELEASE_TAG
    $details = Get-EventDetails -ReleaseEvent $env:RELEASE_EVENT

    $release = Invoke-Gh release view $tag --repo $repo --json 'url,body' | ConvertFrom-Json

    $noteBlocks = ConvertTo-NoteBlocks -Markdown $release.body -RepoUrl $repoUrl
    $message = New-TeamsMessage -Details $details -RepoName $repoName -Tag $tag -Sha $env:TARGET_SHA `
        -NoteBlocks $noteBlocks -ReleaseUrl $release.url -RunUrl $runUrl

    $json = $message | ConvertTo-Json -Depth 20 -Compress
    Invoke-RestMethod -Uri $env:TEAMS_WEBHOOK_URL -Method Post -ContentType 'application/json; charset=utf-8' `
        -Body ([System.Text.Encoding]::UTF8.GetBytes($json)) | Out-Null

    Write-Host "Release notification for $tag sent to Teams"
}
catch {
    Write-Error "Error sending release notification to Teams: $_"
    exit 1
}
