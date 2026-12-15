# Icebreaker HH-60

TSC compiles these sources into the main client. Covered pickup uses the HH-60 and crew. Regular pickup and cargo use the UH-60.

The [release packager](../../BUILDING.md#package-a-release) verifies the [model and crew files](../../docs/client-content.md#icebreaker-hh-60) before placing them in the client. A source checkout does not include those assets.

Run ./tools/Test-Hh60Synthetic.ps1 from the repository root to check model loading, pooled aircraft, cancellation and pickup handoff without game files. The extraction visuals test also accepts a local scene. See [asset credits](THIRD_PARTY_NOTICES.txt).
