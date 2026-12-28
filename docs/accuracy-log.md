# Accuracy log

Metric: percentage of reference time with the right chord, references reduced to major/minor
(`7` counts as major; `hdim7` is excluded). Measured with `tools/GuitarChords.Bench`.

## Dataset: GuitarSet

GuitarSet (Xi, Bittner, Pauwels, Ye, Bello, ISMIR 2018), CC BY 4.0, https://zenodo.org/records/3371780.
360 recordings of solo acoustic guitar (mono microphone), 6 players, 5 styles, 183 minutes.
Reference: the instructed (lead sheet) chord annotation of each JAMS file.

- **comp**: accompaniment (strummed/picked chords). This is the number that matters for chords.
- **solo**: melodic lines over the same chords. Chords are barely audible, so accuracy is low by nature.
- **train** = players 00–03, used to choose settings. **test** = players 04–05, only for confirmation.

GuitarSet is clean solo guitar: no drums, bass, vocals or mixing. Accuracy on full songs
(e.g. YouTube) is expected to be **lower** and has not been measured yet.

## Results

| Date | Engine settings | train comp | test comp | train solo | test solo |
|---|---|---|---|---|---|
| 2026-12-28 | v1 (phase 1 defaults) | 67.4 % | 53.4 % | 16.2 % | 15.2 % |
| 2026-12-28 | v2: chroma smoothing 4, magnitude^0.5, sharpness 10, key prior 0.1 | **78.6 %** | **60.3 %** | 24.6 % | 26.0 % |

### What was tried (train comp, one change at a time from v1)

| Change | train comp | Kept |
|---|---|---|
| Chroma mean filter ±4 frames (`ChromaSmoothingFrames`) | +5.2 | yes |
| Emission sharpness 20 → 10 | +2.8 | yes |
| Peak magnitude^0.5 (`PeakMagnitudeExponent`) | +2.4 | yes |
| Harmonic/percussive median filter, 9 frames (`HarmonicMedianFrames`) | +1.2 alone, −1.3 combined | no (may help with drums: untested) |
| Template harmonic decay 0.6 → 0.4 | +0.7 alone, −0.6 combined | no |
| Bass chroma bonus 0.3 / 0.6 (`BassWeight`) | −2.5 / −11.3 | no |
| Max frequency 1000 / 4000 Hz | −1.5 / −0.1 | no |
| Window 4096 / hop 1024 | −7.6 | no |
| Templates with 6 harmonics, decay 0.8 | −15.8 | no |
| Stay probability 0.9 / 0.98 | −0.6 / +0.7 | no (no gain once combined) |
| No-chord weight 0.6 / 0.9 | +0.1 / −0.6 | no |
| No beat alignment | +0.3 | no (alignment is needed for the chord sheet) |
| Key prior 0.05 / 0.1 / 0.2 on top of the best combination (`KeyPriorWeight`) | +4.0 / +4.4 / +3.8 | yes (0.1) |
| Beat-synchronous decoding (several settings) | −1.1 to −8.7 | no, code removed |

### Remaining errors (v2, train, comp + solo)

Most errors are chords close to the right one: the fifth (`maj → maj +7`), relative minor/major
(`maj → min +9`, `maj → min +4`) and same root with the wrong quality. Jazz and bossa nova recordings
use 7th, 9th and rootless voicings that templates for plain triads cannot model well.

### Side effects on the synthetic tests (all still pass)

- Sustained chords without a beat: largest chord-change error 53 → 164 ms (limit 250 ms).
- Chords with low noise: 99.4 % → 96.7 %.
- The 24 chords, detuned ±30 cents and strummed progressions: unchanged (100 %, ≤ 8 ms).
