<#
.SYNOPSIS
The first step of every publish workflow: stops a release that is not of the version in Directory.Build.props, and a
by-hand run from a branch other than main.

.DESCRIPTION
The packages, the wheel and the setup are all built at OpenCAD2DVersion of Directory.Build.props, whatever the release is
called. A release v2.1.1 cut while the file still says 2.1.0 would otherwise attach 2.1.0 files to it, and `dotnet nuget push
--skip-duplicate` would end green with nothing published. This fails first, before anything is built.

A run by hand (workflow_dispatch) publishes from whichever branch was picked, with no release to approve it: it is refused
unless the branch is main or -AllowBranch is 'true' (the workflows' allow_branch input).

.PARAMETER EventName
github.event_name: 'release' or 'workflow_dispatch'.

.PARAMETER Tag
The release tag (v2.1.1); empty on a run by hand that names none, where there is nothing to compare.

.PARAMETER Ref
github.ref, as refs/heads/main.

.PARAMETER AllowBranch
'true' to allow a run by hand from a branch other than main.

.PARAMETER PublishMgd
The repository variable PUBLISH_MGD. Only at 'true' is the package OpenCAD2D.Mgd published, and then its readme must name
the version released; else it is left out.

.EXAMPLE
pwsh tools/check-release.ps1 -EventName release -Tag v2.1.1 -Ref refs/heads/main
#>
param(
    [string]$EventName,
    [string]$Tag,
    [string]$Ref,
    [string]$AllowBranch,
    [string]$PublishMgd
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path

$props = Get-Content (Join-Path $root 'Directory.Build.props') -Raw
if ($props -notmatch '<OpenCAD2DVersion>([^<]+)</OpenCAD2DVersion>') {
    throw 'No OpenCAD2DVersion in Directory.Build.props.'
}
$version = $Matches[1].Trim()

if ($Tag -and $Tag -ne "v$version") {
    throw "The release is $Tag, but Directory.Build.props says OpenCAD2DVersion $version (expected v$version). Set the version, merge it, and publish the release again."
}
if ($EventName -eq 'release' -and -not $Tag) {
    throw 'A release event with no tag.'
}
if ($EventName -eq 'workflow_dispatch' -and $Ref -ne 'refs/heads/main' -and $AllowBranch -ne 'true') {
    throw "A run by hand from $Ref is refused: only main publishes. Pick main, or set allow_branch."
}
if ($PublishMgd -eq 'true') {
    $readme = Get-Content (Join-Path $root 'src/OpenCAD2D.Mgd/PACKAGE.md') -Raw
    if (-not $readme.Contains("Include=`"OpenCAD2D.Mgd`" Version=`"$version`"")) {
        throw "src/OpenCAD2D.Mgd/PACKAGE.md does not name version $version of OpenCAD2D.Mgd. Set it there, merge it, and publish again."
    }
    Write-Host 'OpenCAD2D.Mgd is published with this release.'
}
else {
    Write-Host 'OpenCAD2D.Mgd is left out: set the repository variable PUBLISH_MGD to true to publish it.'
}

Write-Host "Release check passed: version $version, event $EventName, tag '$Tag', ref $Ref."
