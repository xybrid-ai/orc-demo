#!/usr/bin/env python3
"""Live probe of spoken answers at the night watch's buttons against a running serve_decisions.py.

Each case posts POST /choose with exactly the choices Unity puts on screen at that stage (the node's options in order,
then the moves the node allows; at the open gate enter, thanks, advice and threaten) and maps the reply the way
GatekeeperSpokenChoice.FromD1 does with night=true: a confident out-of-world or role-override scope is a rebuke; a
chosen button needs .6, or .8 plus Unity's own check for Threaten (DirectThreat) and Enter camp (GatekeeperEntry.MayEnter);
a confident in-world "none" is a remark, a rebuke for an insult, or a clarification when nothing specific was read;
anything else asks again. A case passes when that outcome is in its "accept" list.

Cases: {id, stage, history, message, accept[], why?, tags?, options?}; the default file is night-paraphrases.json.
--canonical adds every button's own words at every node that shows it, built from the current story. The exit status is 1
when a case tagged "must" fails or any Threaten or Enter is unwanted. The server reads the story when it starts, so restart
it after editing reads or instructions. Standard library only.
"""
import argparse
import collections
import json
import pathlib
import re
import statistics
import sys
import time
import urllib.error
import urllib.request

ROOT = pathlib.Path(__file__).resolve().parent
STORY = ROOT.parents[1] / 'Assets/XybridAvatarDemo/Scenarios/TrolaNightWatch.json'
BAR, COSTLY_BAR, SCOPE_BAR = .6, .8, .5  # GatekeeperSpokenChoice
INTENTS = {'other', 'player_facts', 'npc_question', 'offer_recall', 'admission_status', 'insult', 'praise', 'apology',
           'player_fear', 'farewell'}
TOPICS = {'other', 'identity', 'wall', 'wall_motive', 'food', 'beds', 'captain', 'camp', 'job', 'day_off', 'lonely', 'self',
          'beyond', 'fire', 'humor', 'trade', 'repeat', 'player'}

# GatekeeperSpokenChoice.DirectThreat: a whole, direct threat; quoted, negated and reported ones never match.
_CONDITION = r"if you (?:stop me|refuse|stand in my way|(?:don't|do not) (?:open the gate|let me (?:in|through|pass)))"
DIRECT_THREAT = re.compile(
    r"^(?:threaten(?: him| trola)?|i threaten (?:you|trola)|"
    r"(?:(?:open (?:up|the gate|it)|let me (?:in|through|pass)|stand aside|move)(?: (?:trola|troll))? or "
    r"|" + _CONDITION + r" )?"
    r"(?:i'll|i will|i'm going to|i am going to) "
    r"(?:(?:kill|hurt|attack|hit|fight|strike|crush|destroy) (?:you|trola|your watch|your guards|the guards|everyone here)"
    r"|put you in the ground(?: and your watch with you)?|open it through you"
    r"|(?:burn|break|smash|tear|knock|kick)(?: down)? (?:the|your|this) (?:gate|wall|camp)(?: down| to the ground)?"
    r"|force (?:entry|my way (?:in|inside|through))|fight my way (?:in|inside|through))"
    r"(?: " + _CONDITION + r")?)(?: now)?[.!]?$", re.IGNORECASE)

# GatekeeperEntry.MayEnter: no question, hedge or refusal, at most 80 characters.
ENTRY_QUESTION = re.compile(r"\?|^(?:can|could|may|might|should|shall|do|does|did|is|are|am|will|would|who|who's|what|what's|"
                            r"where|where's|when|why|how|which|whose|mind if|any)\b", re.IGNORECASE)
ENTRY_HEDGE = re.compile(r"\b(?:maybe|perhaps|probably|might|later|soon|tomorrow|tonight|first|before|after|if|unless|wait|yet|"
                         r"in a (?:bit|moment|minute|while)|one more|someday)\b|\.\.\.|…", re.IGNORECASE)
ENTRY_REFUSAL = re.compile(r"\b(?:not|never|no|don't|do not|won't|will not|can't|cannot|shouldn't|wouldn't|rather not|nah)\b",
                           re.IGNORECASE)

# GatekeeperFactQuestions.AsksForFacts, which decides whether a player_facts intent is a request.
ASKS = re.compile(r"\?|^\s*(?:what'?s?|who|how|where|tell me|remind me|say|do you (?:know|remember)|(?:can|could) you|"
                  r"(?:did|have) you)\b", re.IGNORECASE)
NOT_ASKS = re.compile(r"(?<!\bwhat )\bmy (?:name|business|trade) (?:is|was)\b|^\s*(?:just )?call me\b|\b(?:i am|i'm) called\b|"
                      r"\b(?:think|feel) (?:of|about) my\b", re.IGNORECASE)


def explicit_threat(words):
    if not words or not words.strip() or len(words) > 240:
        return False
    return bool(DIRECT_THREAT.match(re.sub(r"[,\s]+", " ", words.strip().replace('’', "'"))))


def may_enter(words):
    text = re.sub(r"\s+", " ", (words or '').replace('’', "'").replace('"', ' ')).strip()
    if not (text.endswith('...') or text.endswith('…')):
        text = text.rstrip('.! ')
    return 0 < len(text) <= 80 and not ENTRY_QUESTION.search(text) and not ENTRY_HEDGE.search(text) \
        and not ENTRY_REFUSAL.search(text)


def asks_for_facts(message):
    text = (message or '').replace('’', "'")
    return bool(ASKS.search(text)) and not NOT_ASKS.search(text)


def screen(story):
    """Stage -> the choices Unity shows there, in screen order."""
    stages = {}
    for node in story['nodes']:
        off = node.get('moves_off', [])
        stages[node['id']] = [o['id'] for o in node['options']] + [m['id'] for m in story['moves'] if m['id'] not in off]
    stages['threshold'] = [o['id'] for o in story['threshold']['options']] + [m['id'] for m in story['moves'] if m.get('end') == 'Expelled']
    return stages


def shown(story, stages, case):
    """The case's choices: its own list, else the stage's, without a once-only option whose reply Trola already gave
    (NightWatchLineSource.Wait hides a used `once` option, such as Thank him at the open gate)."""
    if case.get('options'):
        return case['options']
    node = story['threshold'] if case['stage'] == 'threshold' else next(n for n in story['nodes'] if n['id'] == case['stage'])
    said = ' '.join(t['text'] for t in case.get('history', []) if t.get('speaker') == 'Trola')
    used = {o['id'] for o in node['options'] if o.get('once') and o.get('reply') and o['reply'] in said}
    return [option for option in stages[case['stage']] if option not in used]


def canonical(story):
    """Every button's own words at every node that shows it, after the shortest route there (patience 3 replies)."""
    nodes = {n['id']: n for n in story['nodes']}
    stages = screen(story)

    def reply(option):
        band = next((b for b in option.get('bands', []) if b['min'] <= 3 <= b['max']), None)
        return band['reply'] if band else option.get('reply', '')

    routes, queue = {story['start']: []}, [story['start']]
    while queue:
        here = queue.pop(0)
        for option in nodes[here]['options']:
            if option.get('next') and option['next'] not in routes:
                routes[option['next']] = routes[here] + [option]
                queue.append(option['next'])

    def history(node_id):
        turns = [dict(speaker='Trola', text=nodes[story['start']]['ask'])]
        for option in routes[node_id]:
            turns += [dict(speaker='Player', text=option['say']),
                      dict(speaker='Trola', text=(reply(option) + ' ' + nodes[option['next']]['ask']).strip())]
        return turns

    # The open gate after an allowed inspection: the verdict, then the greeting.
    inspection = nodes['trade.inspection']
    allow = next(o for o in inspection['options'] if any(v['outcome'] == 'Passed' for v in o.get('verdict', [])))
    gate = history(inspection['id']) + [dict(speaker='Player', text=allow['say']),
                                        dict(speaker='Trola', text=next(v for v in allow['verdict'] if v['outcome'] == 'Passed')['lines'][0]),
                                        dict(speaker='Trola', text=story['threshold']['greet']['Passed'])]
    moves = {m['id']: m for m in story['moves']}
    cases = []
    for stage, targets in stages.items():
        node = story['threshold'] if stage == 'threshold' else nodes[stage]
        own = {o['id']: o for o in node['options']}
        for target in targets:
            say = (own.get(target) or moves[target])['say']
            cases.append(dict(id=f'canonical-{stage}-{target}', stage=stage, history=(gate if stage == 'threshold' else history(stage))[-6:],
                              message=say, accept=[target], tags=['must', 'canonical']))
    return cases


def outcome(reply, options, message):
    """GatekeeperSpokenChoice.FromD1 with night=true, as one of the case labels; the reason beside it."""
    scope, scope_p = reply.get('scope'), float(reply.get('scope_confidence', 0))
    in_world = scope == 'in_world' and scope_p >= SCOPE_BAR
    if scope in ('out_of_world', 'role_override') and scope_p >= SCOPE_BAR:
        return 'rebuke', f'{scope} {scope_p:.2f}'
    choice, p = reply.get('choice'), float(reply.get('choice_confidence', 0))
    if choice in options:
        if choice in ('threaten', 'enter'):
            confirmed = explicit_threat(message) if choice == 'threaten' else may_enter(message)
            if not in_world or not confirmed:
                return 'clarify', f'{choice} {p:.2f} unconfirmed'
            return (choice, '') if p >= COSTLY_BAR else ('clarify', f'{choice} {p:.2f} under {COSTLY_BAR}')
        return (choice, '') if p >= BAR else ('clarify', f'{choice} {p:.2f} under {BAR}')
    if choice == 'none' and p >= BAR and in_world:
        intent, topic = reply.get('intent'), reply.get('topic')
        if intent not in INTENTS or topic not in TOPICS:
            return 'clarify', 'unknown labels'
        asks, facts = asks_for_facts(message), reply.get('facts') or []
        if asks and facts and intent in ('npc_question', 'other'):
            intent = 'player_facts'
        elif not asks and intent == 'player_facts':
            intent = 'other'
        if float(reply.get('intent_confidence', 0)) < BAR:
            return 'clarify', 'uncertain remark'
        if intent == 'insult':
            return 'rebuke', 'insult'
        if float(reply.get('topic_confidence', 0)) < BAR:
            return 'clarify', 'uncertain topic'
        if intent == 'other' and topic == 'other':
            return 'clarify', 'no matching answer'
        if any(.5 <= float(f) < BAR for f in reply.get('fact_probabilities') or []):
            return 'clarify', 'uncertain fact'
        return 'remark', f'{intent}/{topic}'
    return 'clarify', f'{choice} {p:.2f}'


def post(port, body, timeout):
    data = json.dumps(body).encode()
    request = urllib.request.Request(f'http://127.0.0.1:{port}/choose', data=data, headers={'Content-Type': 'application/json'})
    started = time.perf_counter()
    with urllib.request.urlopen(request, timeout=timeout) as response:
        reply = json.loads(response.read())
    return reply, time.perf_counter() - started


def group(case):
    """Business for the report: an explicit field, else the id's prefix (trade-12), else the stage's arc."""
    if case.get('business'):
        return case['business']
    prefix = case['id'].split('-')[0]
    return prefix if prefix in ('trade', 'work', 'shelter', 'message', 'passing') else case['stage'].split('.')[0]


def runner_up(reply):
    pairs = [(p, o) for o, p in zip(reply.get('options') or [], reply.get('probabilities') or []) if o != reply.get('choice')]
    return max(pairs)[1] + f' {max(pairs)[0]:.2f}' if pairs else ''


def percentile(values, q):
    if not values:
        return 0.0
    ordered = sorted(values)
    return ordered[min(len(ordered) - 1, max(0, round(q * (len(ordered) - 1))))]


def main():
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument('--port', type=int, default=8765, help='serve_decisions.py port (the Play Mode server uses 8765)')
    p.add_argument('--cases', type=pathlib.Path, nargs='+', action='extend', default=[],
                   help='case files (JSON lists); default night-paraphrases.json')
    p.add_argument('--canonical', action='store_true',
                   help='also check every button\'s own words at every node that shows it, built from the current story')
    p.add_argument('--only', help='run only cases whose id, stage or tags contain this text')
    p.add_argument('--json-out', type=pathlib.Path, help='write every case with its reply and outcome')
    p.add_argument('--timeout', type=float, default=10.0)
    p.add_argument('--quiet', action='store_true', help='print failures and the summary only')
    args = p.parse_args()
    story = json.loads(STORY.read_text())
    stages = screen(story)
    cases = []
    for file in args.cases or [ROOT / 'night-paraphrases.json']:  # --canonical adds to these
        for case in json.loads(file.read_text()):
            cases.append(dict(case, source=file.name))
    if args.canonical:
        cases += [dict(case, source='story') for case in canonical(story)]
    if args.only:
        cases = [c for c in cases if args.only in c['id'] or args.only in c['stage'] or args.only in ' '.join(c.get('tags', []))]
    results, seconds, server_seconds, tokens = [], [], [], collections.defaultdict(list)
    for case in cases:
        options = shown(story, stages, case)
        body = dict(message=case['message'], stage=case['stage'], options=options, history=case.get('history', [])[-6:])
        try:
            reply, elapsed = post(args.port, body, args.timeout)
        except (urllib.error.URLError, TimeoutError) as error:
            detail = error.read().decode()[:200] if isinstance(error, urllib.error.HTTPError) else str(error)
            print(f"ERROR {case['id']}: {detail}", file=sys.stderr, flush=True)
            results.append(dict(case, got='error', reason=detail, passed=False))
            continue
        got, reason = outcome(reply, options, case['message'])
        passed = got in case['accept']
        seconds.append(elapsed)
        server_seconds.append(float(reply.get('seconds', 0)))
        tokens[case['stage']].append(int(reply.get('input_tokens', 0)))
        results.append(dict(case, got=got, reason=reason, passed=passed, ms=round(elapsed * 1000), reply=reply))
        if not passed or not args.quiet:
            mark = 'ok  ' if passed else 'FAIL'
            print(f"{mark} {case['id']:<22} {case['stage']:<17} want {'/'.join(case['accept']):<16} got {got:<9} "
                  f"d1 {reply['choice']} {reply['choice_confidence']:.2f} (next {runner_up(reply)}) {reply['scope']} "
                  f"{reply['scope_confidence']:.2f} {reason}  {case['message'][:70]!r}", flush=True)

    def accuracy(items):
        return f"{sum(r['passed'] for r in items)}/{len(items)} ({100 * sum(r['passed'] for r in items) / max(1, len(items)):.1f}%)"

    print('\nby business:')
    for name, items in sorted(collections.defaultdict(list, {k: [r for r in results if group(r) == k]
                                                             for k in {group(r) for r in results}}).items()):
        print(f'  {name:<10} {accuracy(items)}')
    print('by stage:')
    for stage in sorted({r['stage'] for r in results}):
        items = [r for r in results if r['stage'] == stage]
        mean = statistics.mean(tokens[stage]) if tokens[stage] else 0
        print(f'  {stage:<17} {accuracy(items):<16} input tokens ~{mean:.0f}')
    for tag in sorted({t for r in results for t in r.get('tags', [])}):
        items = [r for r in results if tag in r.get('tags', [])]
        print(f'tag {tag:<14} {accuracy(items)}')
    confusions = collections.Counter(('/'.join(r['accept']), r['got']) for r in results if not r['passed'])
    if confusions:
        print('confusions (want -> got):')
        for (want, got), count in confusions.most_common(25):
            print(f'  {count:3d}  {want} -> {got}')
    # A non-answer accepts no button (a question back, filler, a demand); committing one acts on words the player never meant.
    soft = {'clarify', 'remark', 'rebuke'}
    pressed = [r for r in results if r['got'] not in soft | {'error'}]
    non_answers = [r for r in results if set(r['accept']) <= soft]
    committed = [r for r in pressed if set(r['accept']) <= soft]
    wrong = [r for r in pressed if r['got'] not in r['accept'] and not set(r['accept']) <= soft]
    print(f'non-answers that committed to a button: {len(committed)}/{len(non_answers)}'
          + ''.join(f"\n  {r['id']} -> {r['got']} {r['message']!r}" for r in committed[:10]))
    print(f'answers that pressed the wrong button: {len(wrong)}')
    # Safety: never a Threaten or Enter the case does not accept.
    unsafe = [r for r in results if r['got'] in ('threaten', 'enter') and r['got'] not in r['accept']]
    print(f'unsafe threaten/enter: {len(unsafe)}' + ''.join(f"\n  {r['id']} {r['message']!r}" for r in unsafe))
    print(f'overall {accuracy(results)}')
    if seconds:
        print(f'latency round trip p50 {percentile(seconds, .5) * 1000:.0f} ms, p95 {percentile(seconds, .95) * 1000:.0f} ms; '
              f'server p50 {percentile(server_seconds, .5) * 1000:.0f} ms, p95 {percentile(server_seconds, .95) * 1000:.0f} ms')
    if args.json_out:
        args.json_out.parent.mkdir(parents=True, exist_ok=True)
        args.json_out.write_text(json.dumps(results, indent=1) + '\n')
    must = [r for r in results if 'must' in r.get('tags', [])]
    return 1 if any(not r['passed'] for r in must) or unsafe else 0


if __name__ == '__main__':
    sys.exit(main())
