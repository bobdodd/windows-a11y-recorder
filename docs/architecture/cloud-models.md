# Cloud Models: Claude Through the Anthropic API

## Status

Proposed 2026-11-11. Steps 1 and 2 of "Build order", the provider and
the request in `Recorder.Analysis` and the player, are built and tested
in the Linux build environment, the request against a fake server; where
they differ from the design, "As built: step 1" and "As built: step 2"
say so. On 2026-11-15 the Claude models moved into each project's
settings and the Model profiles window was removed; "As built: Claude
models in the project's settings" says how. Step 3, the run on the development PC with the owner's key,
passed on 2026-11-11 for the check, the summary and the summary with
vision with Opus 5.5; Sonnet 5.5 was not run. See
[the validation plan](../validation/cloud-models-plan.md), "Results". The owner's decisions of 2026-11-11 are in
"Decisions (2026-11-11)". The Android checks, which follow this work,
are planned separately; their one decision so far is recorded here
because it limits what is sent.

Statements below are marked as checked in Anthropic's documentation (with
its address), checked in this repository's source, or inference.

## The problem

The local models tried so far (Qwen3.6 35B A3B and Gemma 4 on the
development PC, see [the model trials](model-trials-2026-10-20.md)) did not
write reports good enough to use with a client (owner, 2026-11-11). The
analysis worker sends requests only to servers on this PC or the local
network: `EndpointPolicy` refuses any other address, and
[the analysis runner](analysis-runner.md), "4. The endpoint", made
sending recordings to an outside service "a separate decision, not a
setting" (checked in source). This plan is that decision, for one
service: Claude through the Anthropic API, with the owner's own API key.

## Decisions (2026-11-11)

1. **Claude first.** The cloud profile is built before the Android
   checks, as it is the smaller change and improves the existing desktop
   reports too.
2. **A Claude profile is the permission.** Choosing a profile that sends
   to Anthropic, when queuing a task, is the permission to send that
   recording's facts and pictures to Anthropic. There is no separate mark
   on the recording and no question per task. The player shows which
   profiles send to Anthropic, so the choice is visible where it is made.
3. **Testing stays AI-free where it can.** "As far as possible testing
   should be AI-free both for cost and repeatability, I expect to use AI
   to help with summary reports and vision-centric tests only" (owner).
   The Android checks are the recorder's own rules; a model is used for
   the summary reports and for tests that need a picture to be looked at,
   decided test by test. The owner clarified the rule on 2026-11-15:
   "The rule is really AI only when non-AI cannot do the test. The
   biggest group is vision AI." (`android-vision-checks.md`)
4. **The API key is the owner's.** It is typed into the recorder on the
   PC that runs the worker, and kept there, protected with the Windows
   Data Protection API, as a network profile's key already is (checked
   in source: `CurrentUserApiKeyProtector`). It is never written to the
   repository, a log, a report or an attempt's record.

## What the Anthropic API requires

Checked in Anthropic's documentation on 2026-11-11.

- **Address and headers.** Requests go to `https://api.anthropic.com`,
  `POST /v1/messages`, with the key as `Authorization: Bearer` (or the
  older `x-api-key`), `anthropic-version`, and `content-type:
  application/json`. A key not scoped to a workspace also needs
  `anthropic-workspace-id`. Each response carries a `request-id`
  ([API overview](https://platform.claude.com/docs/en/api/overview)).
- **Version.** The latest `anthropic-version` is `2026-10-21`, which
  removes `temperature`, `top_p` and `top_k`: sending any of them is a
  400 error on every model
  ([versions](https://platform.claude.com/docs/en/api/versioning)).
- **No temperature and no seed.** On Claude Opus 5.5, Sonnet 5.5 and
  Haiku 5.5, a non-default `temperature`, `top_p` or `top_k` is a 400
  error on every request, whatever the version
  ([thinking](https://platform.claude.com/docs/en/build-with-claude/thinking)).
  Anthropic's migration guide adds that `temperature = 0` "never
  guaranteed identical outputs on prior models"
  ([Opus 5.5 migration guide](https://platform.claude.com/docs/en/models/opus-5-5/migration-guide)).
  The Messages API has no seed (inference: none is documented in the
  pages read).
- **Thinking.** Opus 5.5 always thinks (adaptive thinking, which cannot
  be turned off); Sonnet 5.5 and Haiku 5.5 think by default
  ([API primer](https://platform.claude.com/docs/en/claude_api_primer)).
  How much is steered by `output_config.effort`: `low`, `medium`, `high`,
  `xhigh` or `max`, with defaults of `medium` for Opus 5.5 and Haiku 5.5
  and `high` for Sonnet 5.5
  ([effort](https://platform.claude.com/docs/en/build-with-claude/effort)).
  Thinking is returned with an empty `thinking` field unless asked for
  ([Opus 5.5 migration guide](https://platform.claude.com/docs/en/models/opus-5-5/migration-guide)).
- **Structured output.** A JSON schema is sent as `output_config.format`
  with `type: "json_schema"`. Every object must have
  `additionalProperties: false`; `minLength`, `maximum` and similar
  limits are not supported (a 400 error); a request may have at most 24
  optional parameters and 16 with union types. A refusal ends with
  `stop_reason: "refusal"` and may not match the schema; an answer cut
  off ends with `stop_reason: "max_tokens"`
  ([structured outputs](https://platform.claude.com/docs/en/build-with-claude/structured-outputs)).
- **Pictures.** Up to 600 a request (100 on models with a 200k context),
  each at most 8,000 by 8,000 pixels and 10 MB in base64, in a request of
  at most 128 MB. Claude 4.7 and later models take a long edge of up to
  2,576 pixels and 4,784 visual tokens of 28 by 28 pixels before
  shrinking a picture. With more than 20 pictures a stricter size limit
  applies; at most 3,000 pixels on each side stays within it
  ([vision](https://platform.claude.com/docs/en/build-with-claude/vision)).
  The Pixel's 1080 by 2404 pictures are within the long-edge limit and
  are sent at full size (inference from those limits).
- **Models and prices.** Per million tokens, input then output: Opus 5.5
  $4 and $20, Sonnet 5.5 $2 and $10, Haiku 5.5 from $0.10 and $0.50;
  the Batch API halves them
  ([pricing](https://platform.claude.com/docs/en/about-claude/pricing)).
  Each has a 1M-token context and 128K output tokens
  ([models overview](https://platform.claude.com/docs/en/models/overview)).
- **What happens to what is sent.** For API users, Anthropic deletes
  inputs and outputs within 30 days, unless agreed otherwise (zero data
  retention), needed for its usage policy, or required by law
  ([data retention](https://privacy.claude.com/en/articles/7996866-how-long-do-you-store-my-organization-s-data)).
  By default it does not use API inputs or outputs to train its models
  ([model training](https://privacy.claude.com/en/articles/7996868-is-my-data-used-for-model-training)).
  The Fable and Mythos models need 30-day retention, so zero data
  retention is not available for them
  ([API and data retention](https://platform.claude.com/docs/en/manage-claude/api-and-data-retention)).
  Whether a client allows its app's content to be sent is for the owner
  to settle with the client; the recorder does not decide it.

## Proposed design

### 1. A provider in the profile

A profile gains `"provider"`: `"openai-compatible"`, as every profile is
now and the default when absent, or `"anthropic"`. An Anthropic profile
holds the model ID (such as `claude-opus-5-5`), the output limit, the
effort, and the protected key, and no local model file, temperature,
seed or sampling options. The settings file reports any of those on an
Anthropic profile as a problem, as it reports other broken rules, so a
task never runs with a setting that was silently dropped.

### 2. One outside address, only for that provider

`EndpointPolicy` keeps refusing every address outside this PC and the
local network, with one exception: an Anthropic profile, whose endpoint
must be exactly `https://api.anthropic.com`. Any other outside address,
or that address on a profile of another provider, or over plain HTTP, is
refused as now. The exception is in code, not a setting.

### 3. The request

The worker builds the body once, hashes it and sends it exactly as
hashed, as now. For an Anthropic profile it is the Messages API's form:
the instructions as `system`, one user message with the input text and
each picture as a base64 `image` block after a line "Picture
<reference>:", as the chat request does now (checked in source:
`ChatRequest.Build`), `max_tokens`, `output_config.effort`,
`output_config.format` with the step's schema, and `stream: true`.
`anthropic-version` is fixed in the source at `2026-10-21`, so a change
of version is a change of the recorder. The schema is the step's
`ClaimCheck.Schema` with `additionalProperties: false` added to every
object and `minLength` removed; the worker's own check of the answer
still refuses an empty statement, as it does now.

Prompt caching was not asked for at first. It is now asked for only by a
request that names its own cache points; see "As built: prompt caching in
the request (2026-12-25)". The Batch API is left for later: its half price
suits whole reports, but its answers can take hours.

### 4. The answer

The worker reads the streamed events: the text deltas of the answer,
which it watches for loops as it watches llama.cpp's; the thinking
blocks, kept with the attempt where any text is given; and the final
`stop_reason` and token counts. `end_turn` is a finished answer;
`max_tokens` is the answer that reached the output limit, handled as
now; `refusal` is a failed attempt whose reason is the refusal, not
repaired and not sent again. Each attempt also records the `model`
the response names, its `request-id`, the version header, the effort,
and the input, output and thinking token counts.

A 429, a 529 or a 5xx answer, or a broken connection, is the service
being busy or failing, not the model's answer: the worker waits, for
the time a `retry-after` header gives or 30 seconds, and tries again,
three times, then fails the step saying what it was told. A 400 is the
request being refused and is not sent again, as now.

### 5. Repeatability

Answers from Claude cannot be repeated on request, as there is no seed
and no temperature. What the recorder keeps:

- **Reuse.** A step whose request is unchanged reuses its accepted
  answer, as now (checked in source: the accepted attempt is reused
  when its input SHA-256 matches). Running a report again therefore
  gives the same report, unless the recording, the prompt, the profile
  or the recorder changed. The step's identity for a Claude profile is
  the request's SHA-256, the model ID, the `anthropic-version`, and
  the parameters.
- **Recovery without seeds.** Where an answer loops or fails its
  checks, the worker sends the same request again, up to the same three
  tries the seeds give now, and keeps the first that passes. Each try is
  recorded. Running it again later may give a different answer, and the
  report says which profile wrote it, so a reader knows it was not a
  repeatable result.

### 6. The player

- **Profiles window.** "Add a Claude profile" asks for the model (Opus
  5.5, Sonnet 5.5 or Haiku 5.5, or another model ID typed in), the
  effort, the output limit, and the key, in a password box that is
  never shown again once saved. "Check the profile" sends one short
  request, without a recording, and shows the model's name and the
  tokens used, or Anthropic's error.
- **Choosing a profile.** Profiles that send to Anthropic are listed
  with "(sends to Anthropic)" after their name, wherever a profile is
  chosen.
- **Cost.** Each task's row on the Analysis tab shows its input and
  output tokens and an estimate in US dollars, from prices held in the
  profile, filled in from Anthropic's prices of 2026-11-11 and
  editable, since prices change.
- **The worker's pause.** The worker pauses while a recording runs, as
  now, also for Claude profiles; it keeps the recording's PC quiet, even
  though a Claude request does not use the graphics card.

### 7. Defaults

New Claude profiles have an output limit of 32,000 tokens, since
thinking counts toward it (inference from the effort documentation's
advice to set a large `max_tokens` at higher effort), and the model's
own default effort. Which model writes which step is chosen per task, as
now; the owner compares Opus 5.5 and Sonnet 5.5 on a recording already
reported with Qwen3.6.

## Build order

1. **The provider and the request** (`Recorder.Analysis`): the profile's
   provider, the settings file's rules, the endpoint exception, the
   Messages request and its streamed answer, the retries, and what each
   attempt records. Tested against a fake server in the unit tests; no
   key is needed to build or test it.
2. **The player**: adding and checking a Claude profile, the key box,
   "(sends to Anthropic)", and tokens and cost on the Analysis tab.
3. **On the development PC**: the owner adds the key, checks the
   profile, then runs "Summarise this recording" on a recording already
   summarised with Qwen3.6, with Opus 5.5 and then Sonnet 5.5, and
   compares the reports and their costs.

## As built: step 1 (2026-11-11)

Checked in source, and in the unit tests against a fake server; nothing
here has been sent to Anthropic yet, so the request's acceptance by the
real service is step 3's check.

- **Profiles.** `"provider"` is read as designed; an unknown provider is
  a problem in the settings file. A Claude profile with a local server
  (`local`), a model file, a temperature, a seed, thinking or sampling
  options, or no key is reported and not used; its only generation
  setting is `maxTokens`, 32,000 when absent. `"effort"` is `low`,
  `medium`, `high`, `xhigh` or `max`, only on a Claude profile; absent,
  the model's own default is used and no effort is sent.
- **The address.** `EndpointPolicy` allows a Claude profile only
  `https://api.anthropic.com` on port 443, with no path, query or user
  name, and does not look the name up to check for a local address, as
  it does for other profiles. The key goes in an `Authorization: Bearer`
  header with `anthropic-version: 2026-10-21`. `anthropic-workspace-id`
  is not sent, so the key must belong to a workspace (inference from
  Anthropic's API overview; to check in step 3).
- **The request.** Built by `AnthropicMessages.Build` as designed, hashed
  and sent as hashed. A step that needs the one-line grammar cannot be
  sent to Claude and is refused when built.
- **Retries, in two places.** The endpoint retries only before the answer
  starts: a 429, a 5xx (529 included) or a failed connection is waited
  out for the `retry-after` time (at most 5 minutes) or 30 seconds, up to
  3 more tries, then the step's attempt fails saying what each try was
  told. Any other error status is a refused request and is not sent
  again. Once the answer has started, an `error` event or a stream cut
  off before `message_stop` fails that attempt.
- **Attempts.** A failed attempt (a loop, a failed check, `max_tokens`,
  an error part way through, or a busy service after its retries) is
  followed by the same request again, until the step has failed
  `maxAttempts` times (3 by default, the first included), as seeds are
  now. `refusal` fails the step at once, as designed.
- **What an attempt records.** As for a local model, plus the response's
  `request-id` and the `model` it names, in two new columns (migration
  0041). The attempt's basis is `service`, with no model SHA-256; its
  request SHA-256 covers the model ID, the version and the parameters
  (`provider`, `anthropic_version`, `max_tokens`, `effort`,
  `output_format`, sections and pictures). Input and output tokens are
  recorded as now; thinking tokens "are billed as output tokens, even
  when the thinking text isn't returned" (checked in
  [Anthropic's thinking documentation](https://platform.claude.com/docs/en/build-with-claude/thinking)),
  so there is no separate thinking count. The times are measured by the worker:
  from sending to the first content block, then to the end.
- **Thinking.** On Claude 5 models thinking is on, and its text is
  omitted unless `display` asks for it (checked in the same page). The
  request does not ask for it, so design 4's "thinking blocks, kept with
  the attempt" does not apply: where an answer does stream thinking, its
  text is read but, as for a local model, kept only in a trial's files,
  not in the catalog.
- **Reuse.** An unchanged step reuses its accepted answer, as designed;
  the catalog's match on the model SHA-256 treats two missing values as
  equal, so a Claude step can be matched.
- **Local models.** A Claude step neither unloads nor waits for the local
  model, which stays loaded for the next local step.
- **Trials.** A trial with a Claude profile may set only `max_tokens`.
- **The report.** Its model lines say the step was sent to Anthropic,
  name the model Anthropic served, and say the model has no SHA-256
  here and its answers cannot be repeated on request.
- **Checked in step 3.** Anthropic's structured outputs accepted the
  larger schemas, with their long `enum` lists of references, in every
  step of a summary with vision of a 34-second cnib.ca recording; see
  [the validation plan](../validation/cloud-models-plan.md), "Results".

## As built: step 2 (2026-11-11)

Checked in source and in the unit tests; the windows themselves are
checked only on Windows, in [the validation plan](../validation/cloud-models-plan.md).

Replaced on 2026-11-15 by "As built: Claude models in the project's
settings": the windows below are gone, and what they set is now a
default in the project's settings. The description is kept as the record
of what was built.

- **"Add a Claude profile..."**, a button in the Model profiles window,
  opens a window of its own: the model (Claude Opus 5.5, Sonnet 5.5 or
  Haiku 5.5, with their IDs `claude-opus-5-5`, `claude-sonnet-5-5` and
  `claude-haiku-5-5`, checked in
  [Anthropic's models overview](https://platform.claude.com/docs/en/models/overview),
  or another model ID typed in), the profile's name, the effort (the
  model's default or one of the five), the output limit (32,000), and
  the key in a password box. The profile takes text and images, as
  every current Claude model takes images (same page). The key is
  protected for the Windows user before it is written and is not shown
  again. A profile of the same name is not replaced.
- **The key is pasted once (2026-11-15).** So that Sonnet 5.5 and Haiku
  5.5 can be added beside Opus 5.5 and chosen in a project's settings,
  the key box can be left empty where another Claude profile already
  has a key: its label then names that profile, and the new profile
  takes the same protected key. The model list starts on the first model
  with no profile yet. The models offered are unchanged: Anthropic's
  overview and pricing page, read again on 2026-11-15, list the same
  IDs and prices, and Fable 5.2 (US$8 and US$40) stays out, as it was on
  2026-11-11.
- **Not made a default.** Unlike a model set up on this PC, a new Claude
  profile is not made the default for anything, and where no default is
  set the player offers first a profile that does not send to Anthropic.
  A Claude profile is used only where it was chosen: in the Analysis
  tab's profile list for a task, or as a default in the Model profiles
  window. "Add vision to the summary" uses the default for images, so a
  Claude profile made that default is the choice for vision.
- **Prices.** A Claude profile holds `"prices"`:
  `inputPerMillion` and `outputPerMillion` in US dollars, and, for Haiku
  5.5, `longPrompt` with `overTokens` (100,000) and its higher prices,
  filled in from
  [Anthropic's pricing page](https://platform.claude.com/docs/en/about-claude/pricing)
  of 2026-11-11: Opus 5.5 $4 and $20, Sonnet 5.5 $2 and $10, Haiku 5.5
  $0.10 and $0.50, or $0.50 and $2.50 for a prompt over 100,000 tokens.
  The prices may hold `"cache"`, with `writePerMillion` and
  `readPerMillion`, and so may the long-prompt prices. The offered models
  hold them, from the same page read on 2026-12-25: Opus 5.5 $5 and
  $0.20, Sonnet 5.5 $2.50 and $0.10, Haiku 5.5 $0.125 and $0.01, or
  $0.625 and $0.05 over 100,000 tokens. The write price is the
  five-minute one (1.25 times the input price), as the recorder asks for
  no longer cache life; the one-hour price is not held. A cache entry
  without both prices, or with one below zero, makes the prices invalid.
  A model ID typed in has no prices until they are entered. Prices are
  recorded with each attempt, so a later change of price does not
  change an earlier task's estimate.
- **The Model profiles window**, for a Claude profile, shows the model
  and whether a key is saved, and in place of the local settings: the
  output limit, the effort, the two prices, and "New API key, only to
  replace the saved one". "Check the profile" sends the saved profile
  one question ("Answer with the one word: ready.", with an output limit
  of 1,024 so that the model's thinking fits), without a recording, and
  shows the model Anthropic names, the tokens, the estimated cost, the
  stop reason, the request ID and the answer, or Anthropic's error. It is
  asked once, not again when Anthropic is busy, so the window is not
  kept waiting.
- **"(sends to Anthropic)"** follows a Claude profile's name in the
  Analysis tab's profile list, the Model profiles window's list and its
  two default lists, and the status line when a task is queued.
- **Tokens and cost.** A task's row on the Analysis tab gains a line
  such as "Sent to Anthropic: 3 attempts, 123,456 input and 7,890 output
  tokens, about US$0.65 at the profile's prices. Anthropic's bill is the
  record of what was charged." It counts the attempts sent, failed ones
  included, and not those reused from an earlier task, which cost
  nothing again; it is updated while the task runs. Where an attempt has
  no token counts, such as one cut off before Anthropic gave them, or
  the profile has no prices, the line says there is no cost estimate and
  why.

## As built: Claude models in the project's settings (2026-11-15)

Checked in source and in the unit tests; the window itself is checked
only on Windows. The owner asked: "Each selected model gets it's own
profile for that project, and has reasonable default values. Get rid of
the generic model profiles. You have made things way too complicated. I
choose Haiku and add my API key and it should work. This is a project
based interface."

- **Offered in every project.** Each project's three model lists offer
  Claude Opus 5.5, Claude Sonnet 5.5 and Claude Haiku 5.5, each with
  "(sends to Anthropic)" after it, then the models set up on this PC. No
  profile has to be made first. Fable 5.2 stays out, as decided on
  2026-11-11.
- **Defaults, not settings.** A Claude model chosen in a project is
  used with the model's own effort (none is sent), an output limit of
  32,000 tokens, text and images, Anthropic's address, and the prices of
  [Anthropic's pricing page](https://platform.claude.com/docs/en/about-claude/pricing)
  read again on 2026-11-15, unchanged since 2026-11-11. The model IDs are
  those of [Anthropic's models overview](https://platform.claude.com/docs/en/about-claude/models/overview),
  read the same day. There is nothing to edit.
- **The key is the project's.** The project settings window has a
  password box, "Anthropic API key, for the Claude models", and says
  whether a key is saved for the project. The key is protected for the
  Windows user before it is written to the catalog (migration 0046,
  `projects.anthropic_api_key`) and is not shown again; a key pasted
  later replaces it, and an empty box keeps it. Save refuses a Claude
  model while the project has no key, saying so.
- **Checked again at each step.** The worker reads the project's models
  and key before each model step, as for the models themselves; where a
  Claude model is chosen and the project has no key, the step asks no
  model and fails the task saying so.
- **What was removed.** The Model profiles window, with "Add a Claude
  profile...", "Check the profile" and the local profiles' editor, and
  the Analysis menu's "Model profiles...". A Claude profile already in
  the analysis settings file is no longer read, so its key is not used:
  the key is pasted once in each project's settings. A project that
  chose "Claude Opus 5.5" keeps that choice, which is now the project's
  own Opus 5.5. Local models are still set up with "Set up models..." in
  the Analysis menu, with that window's settings.

## As built: prompt caching in the request (2026-12-25)

Phase P of the [plan before the next phone test](android-exploration-pre-retest-plan.md),
first part: the request and the answer. Checked by unit tests against a
stand-in for Anthropic's API, and first sent to Anthropic on 25 December;
see "Measured on 25 December" below.

- **A request may be in parts.** `ModelRequest.InParts` takes the input as
  texts and pictures in the order they are sent, each with or without a
  cache point after it, and whether a cache point follows the
  instructions. The request's input is the parts' texts joined and its
  pictures the parts' pictures, so it is hashed, counted and checked as any
  other. A request whose parts do not agree with its input and pictures is
  not built.
- **Cache points.** For a profile that sends to Anthropic, each cache point
  is a `cache_control` of type `ephemeral`, the default five minutes, on
  the last block of its part: a text block, or a picture's image block.
  A cache point after the instructions sends `system` as one text block
  that has one. At most 4 cache points are built, as Anthropic refuses
  more ([Anthropic's prompt caching documentation](https://platform.claude.com/docs/en/build-with-claude/prompt-caching),
  read 2026-12-25). The same page gives a minimum of 512 tokens for Claude
  Opus 5.5, Sonnet 5.5 and Haiku 5.5, below which a cache point is ignored
  without an error.
- **A request not in parts is unchanged.** Its body is byte for byte what it
  was, with no cache point, and its recorded settings are unchanged, so a
  stored answer to it is still reused. A request in parts records its cache
  points with its settings as `cache_points`.
- **A local model.** llama.cpp is sent the parts in the same order, with no
  cache point, and `cache_prompt` still false.
- **The answer.** The input tokens are still the total, now also given
  apart as the tokens read from the cache (`cache_read_input_tokens`) and
  written to it (`cache_creation_input_tokens`), from a streamed or a whole
  answer, where Anthropic gives them.
- **The question's hash.** The hash a replay finds stored answers by holds,
  for a request in parts, the order of its texts and pictures, and not its
  cache points: a cache point changes what is paid, not what is asked.
- **The placement question in parts (second part).** The Explore app asks
  "where is the phone" in the order of 19 December: the fixed instructions;
  the project description, with a cache point; the known places in words,
  each with its number, how the recorder holds it, its name and its
  description, with a cache point; then the reference pictures, each after a
  line naming its place and the state the recorder read in it; the windows,
  titles and tree of the screen now; picture 0, the screen now; and the
  question last, with any last answer that could not be used and its
  problem. The reference pictures go to the places the tree ranks highest at
  each decision, so they and their state notes change at almost every
  decision and come after both cache points (checked in code). The
  instructions no longer count the reference pictures, so they do not change
  as places gain pictures. Both cache points are on text, as on 19 December
  a cache point on a picture was not honoured on another route. The
  instructions have no cache point of their own: they and the description
  are fixed for a run, so one point after the description covers both. No
  third cache point is set, as placement asks one question per screen. The
  question is prompt version 2, and its hash differs from the old order's.
  Version 3 adds the model's reading of the place (see "As built: the
  model's reading of a place" below).
  Checked by unit tests, including the body sent to a stand-in for
  Anthropic, and measured on one exploration sent to Anthropic (see
  "Measured on 25 December" below).
- **The old order, for replay.** Without the new order the placement
  question is byte for byte as before (checked by a test that pins its hash
  on the code before the change), so the stored answers of past recordings
  are still found. The replay tool asks in the old order unless given
  `--cached-order`; the live Explore app always asks in the new order. The
  option is temporary, until the corpus is asked again after Phase 1. A
  question the replay writes out for an answer gives its input in the order
  sent, with each picture and cache point in place.
- **Model use per question and per run (third part).** Every Explore model
  question (discovery, screen understanding, placement, route control,
  moving content, focus order, picker and list) adds each answer's token
  counts, as the service gave them, to a tally for that question. Each
  question's note "ended" in the recording then gives its use: the answers,
  the input tokens, of which those read from the prompt cache and those
  written to it, and the output tokens. The run's totals, overall and by
  kind of question, are a last note in the recording, "Recorder model use
  in this exploration", and a line of the exploration report's summary,
  "Model use in this run". Only answers received are counted: a call that
  failed before its answer gave no counts. An answer without counts, such
  as one stopped as it arrived, is counted as an answer and said to have
  given none; an answer without cache counts, such as a local model's, is
  said to have given none, not taken as no caching; nothing is made up. A
  question asked again after an answer not in the form asked is asked
  through the same call, so it is a time asked of its own, except
  discovery's, which asks again within one time. The run is the one Explore
  window's run, so a continued exploration's earlier recordings are not in
  it. The tally is checked by unit tests; the wiring into the app is
  checked by building it, as no test drives the app's window.
- **The cost estimate.** Each answer counted is priced at its profile's
  prices: the input read from the cache at the read price, the input
  written to it at the write price, the rest of the input at the input
  price, and the output at the output price, all at the long-prompt prices
  when the input is over their `overTokens`. Beside it is what the same
  answers would have cost with no prompt cache, every input token at the
  input price, so the saving is shown. Both are given in each question's
  note "ended" and in the run's totals, to 4 decimal places under US$1 and
  to cents above. A profile with no cache prices, whose model is one the
  recorder offers and whose input, output and long-prompt prices are the
  recorder's for it, is a profile made before cache prices were listed:
  its answers are priced with the recorder's cache prices for the model,
  and the words say for how many. Otherwise an answer that read from or
  wrote to the cache under a profile without cache prices, or any answer
  under a profile without prices, is not priced, and the words say how
  many answers counted were not. An answer with no token counts is not
  priced. It is an estimate from the service's counts, not the bill.
  Checked by unit tests (`ModelUsageTests`, `ClaudeProfileTests`); the
  app's wiring by building it.
- **The other Explore questions (fifth part).** Screen understanding,
  route control, moving content, picker and focus order are asked in the
  same order as placement: the instructions; the project description, in
  the words every Explore question gives it, with a cache point after it;
  the rest of the input; the pictures; and any words that ask again after
  an answer out of form, as a last part of their own, so nothing before
  them changes. Before, each held in its instructions something that
  changes from one ask to the next: how many pictures follow (screen
  understanding), the phone rows the pictures show (all but screen
  understanding), whether a reference picture is given (route control),
  how many pictures of the area were kept (moving content), and whether a
  window or a panel opened (picker). A changed start is never read from
  the cache, so these now open the input after the cache point and the
  instructions say the input gives them. Discovery and the list question
  have no project description; each has a cache point after its
  instructions, and the list question's count of views and views to a row
  moved into the input. Each is a new prompt version, and without the
  caching order each is byte for byte as before (checked by tests that pin
  the old questions' hashes and the old discovery and list bodies on the
  code before the change). The live Explore app always asks in the new
  order; the replay tool's `--cached-order` option selects it for screen
  understanding and for focus order in the focus replay. Checked by unit
  tests (`AndroidQuestionCachingTests`), which fail with the caching order
  forced off; the app's wiring by building it; screen understanding,
  picker, discovery and focus order measured on one exploration sent to
  Anthropic (see "Measured on 25 December" below).
- **Limits of the fifth part.** The focus question names the passes that
  ran in its instructions and its answer schema, as the answer is held to
  them; a change to either empties the cache, so its cache is read only
  when the same passes ran as at the last ask (checked in code). Before
  any was sent, the cached start of each question was estimated from its
  length at about 4 characters a token, with the short project description
  of the tests: about 240 tokens for the list question, under the 512-token
  minimum of the
  [prompt caching documentation](https://platform.claude.com/docs/en/build-with-claude/prompt-caching),
  below which nothing is cached and no error is given; about 490 to 600
  for picker, discovery, moving content and route control, near it; and
  about 970 and 1,190 for screen understanding and focus order. Those
  estimates were low by about half (see "Measured on 25 December"
  below). A question asked less often than every five minutes pays the
  write price, 1.25 times the input price, with no read. Questions of
  different kinds do not share a cached start, as their instructions and
  schemas differ; one shared answer schema, as the plan suggests, is not
  built.
- **Measured on 25 December.** One exploration of the Explore Fixture,
  about 5.5 minutes, stopped by hand, with the build of `63e1b8a` and
  Claude Opus 5.5. The figures are from the recording's notes "ended"
  and its last note (observed); the costs are the recorder's estimate
  from the service's counts at list prices, not the bill, and the
  arithmetic was checked by hand.
  - **The run.** 20 questions, 20 answers: 125,535 input tokens, of which
    39,117 read from the cache and 14,483 written to it, and 10,911 output
    tokens. US$0.5862, against US$0.7204 with no prompt cache: about 19%
    less in all, and about 27% less on the input. The output, about 30% of
    the cost with no prompt cache, is not cached.
  - **Placement**, asked 10 times: US$0.2996 against US$0.4041, about 26%
    less, above the 21% estimated offline on 18 December. Both cache
    points worked: the first ask wrote 2,490 tokens; every later ask read
    the 2,481 tokens up to the description; an ask with the same known
    places as the last also read them, 3,848 tokens with 3 places and
    4,408 with 4; and an ask after a place was added or described wrote
    only the known places again, 43 to 1,927 tokens.
  - **Screen understanding**, asked 4 times, wrote its 2,198-token start
    once and read it at the other 3 asks: about 16% less. **Picker**, 3
    times, 1,044 tokens: about 12% less. **Discovery**, twice, four minutes
    apart, 958 tokens: about 9% less.
  - **Focus order**, asked once, only wrote its 2,771-token start, and
    cost about 3.5% more (US$0.0832 against US$0.0804).
  - **Not measured.** The list, route control and moving content questions
    were not asked in the run.
  - **What it changes.** The measured starts were about 1.6 to 2.3 times
    the estimates from length, so picker and discovery are well over the
    512-token minimum, not near it. Route control and moving content,
    estimated at up to 600 tokens, are likely over it, and the list
    question, estimated at 240, may be either side of it (inferred, not
    measured). Why the estimates were low is not checked; the answer
    schema, which the estimates left out, is likely the larger part, as
    discovery has no project description and was still about 1.7 times
    its estimate (inferred).

## As built: the model's reading of a place (2026-12-25)

Phase 1, step 1 of the
[plan before the next phone test](android-exploration-pre-retest-plan.md).

- **The question.** The placement question in the caching order is prompt
  version 4. Its fixed instructions also ask for `layers`, from the top
  down, every layer drawn over other content or over a drawing area,
  whether always there or opened (version 3 said "over the place's own
  content"; see the replay below), each with a kind (panel, card, sheet, drawer, menu, dialog, banner,
  keyboard, backdrop or other), a name, a box and `modal` (modal,
  not_modal or unclear; a backdrop takes its layer's answer), and
  `drawing_areas`, each with a name, a box, the layer it is drawn on (0 for
  the content under every layer) and `map` (map, not_map or unclear). Boxes are
  the visible part in thousandths of picture 0. The schema requires both.
  The words do not change between asks, so they sit in the cached start,
  before the first cache point. The words added are about 1,700
  characters; the cost added is estimated at about US$0.002 to 0.005 per
  answer, mostly the longer answer (inferred, not measured). Checked by
  unit tests.
- **The old order.** Without the caching order the question, its schema
  and its pinned hash are as before. The replay tool's `--cached-order`
  asks the current version, so answers to an earlier version are not
  found in that order.
- **The answer.** The reader takes both lists when asked in the caching
  order and refuses a list out of form or past its limits, naming it, so
  the model is asked again with the problem. Checked by unit tests.
- **The record.** The reading gives boxes in phone pixels over the app's
  rows, what is on top at a point and the layers over a box. It is in each
  placement decision and its line, and each visit keeps the reading of
  the placement it began from when that put the phone on the same screen.
  Checked by unit tests and a scripted exploration.
- **The first replay (version 3).** The replay tool was run over the 25 Dec
  fixture recording with the model asked: 9 placement and 4 naming
  questions, each one fresh call to Claude Opus 5.5 from the development
  sandbox, in the order the recorder sends them, with the recorder's
  answer schema. Input was 145,137 tokens, all written to the cache with
  none read back, and output 5,872 tokens, with 3,248 reasoning tokens
  reported apart (observed in the usage). At list prices that is about
  US$0.84 to 0.91, depending on whether reasoning is billed on top
  (computed). The places, verdicts, maps, drawer and backdrop were read
  right; the bottom sheet over the map was listed in 2 of the 9 readings
  where it shows and the floating search bar in none, even for two
  byte-identical pictures (observed). The words of version 4 are the fix.
- **The second replay (version 4).** The same recording and the same 13
  questions: input 145,689 tokens, again all written to the cache, and
  output 6,577 tokens, with 3,254 reasoning tokens reported apart
  (observed), about US$0.86 to 0.93 at list prices (computed). The places
  and verdicts were the same as in the first replay. The sheet and the
  search bar were listed in all 9 readings where they show, and the two
  round buttons in every reading where the layers card does not cover
  them (observed). Still open: the kind given to one part varies between
  readings (the search bar as card, panel or other; the layers card as
  card or menu), the map's box sometimes runs under the sheet rather than
  stopping at the visible part, and the layers card's modality is unclear
  in every reading (observed). The map's box under the sheet does not
  change what is on top at a point there, as the sheet is listed first
  (checked in code).

## Not covered here

- Other cloud services. Each needs its own decision, and code, as this
  one did.
- The Batch API, and prompt caching for the report steps, until the costs
  of real reports are known.
- The Android checks; see [their plan](android-checks.md).
