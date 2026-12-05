# Opt-in real-time soak: four players for four wall-clock hours (about ten game days), memory and
# save sampled every minute, a prune-and-rejoin cycle every 20 minutes. Not part of the CI gate.
# The server's GC heap is capped at 100 MB so lazy collection is not mistaken for a leak.
#   powershell -NoProfile -ExecutionPolicy Bypass -File Tools/soak-4h.ps1
& (Join-Path $PSScriptRoot 'soak.ps1') -WallHours 4 -HeapLimitMB 100 @args
exit $LASTEXITCODE
