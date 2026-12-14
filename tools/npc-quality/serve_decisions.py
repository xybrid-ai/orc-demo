#!/usr/bin/env python3
"""Local d1 decisions for Play Mode: the pinned checkpoint on the Apple GPU, 127.0.0.1 only.

Unity's GatekeeperDecisionService posts the encounter snapshot and the player's new message.
The reply carries scope, intent, topic and requested player-fact slots; the game's C# policy owns
every effect. Start it before or during Play Mode and leave it running across sessions.
POST /spirit classifies a thought to Vesper, the mind voice, with its own question set and the
same resident model; SpiritPolicy picks her authored answer.
POST /choose reads words spoken at Trola's choice buttons: which on-screen choice they carry out,
or none, plus Trola's intent, topic and fact slots in the same pass. The game owns remark effects.
/decide also asks enter_camp (free talk after admission: are the words going into the camp?); the game
decides whether that may end the encounter (docs/entry.md).
"""
import argparse
import hashlib
import json
import os
import pathlib
import sys
import threading
import time
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

ROOT = pathlib.Path(__file__).resolve().parent
DEFAULT_PORT = 8765
MAX_BODY = 32 * 1024
# Unity waits 4 s for a decision. A request still queued after 3 s answers busy, and health
# reports a decision running longer than 4 s, so stalls and failures send Play Mode back to
# the earlier path instead of costing a clarification on every message.
QUEUE_SECONDS, STALL_SECONDS = 3, 4
OUTCOMES = ('Playing', 'Passed', 'Liked', 'Refused')
SPEAKERS = ('Player', 'Trola')


def questions():
    """Scope and intent, player-fact slots, and one topic choice, packed in a single pass."""
    asked = json.loads((ROOT / 'decision-questions.json').read_text())
    asked.update(json.loads((ROOT / 'decision-fact-slots.json').read_text()))
    asked.update(json.loads((ROOT / 'decision-topics.json').read_text()))
    return asked


def decide_questions():
    """questions() plus enter_camp, for /decide only: /choose and the spirit keep their own sets."""
    asked = questions()
    asked.update(json.loads((ROOT / 'decision-entry.json').read_text()))
    return asked


SLOTS = tuple(json.loads((ROOT / 'decision-fact-slots.json').read_text()))
# Vesper's thoughts: closed stage and mood, the options on screen and her own last words; never patience.
SPIRIT_STAGES = ('name', 'business', 'hub', 'reckoning', 'free_talk')
SPIRIT_MOODS = ('furious', 'annoyed', 'wary', 'listening', 'warm')
SPIRIT_SPEAKERS = ('Player', 'Spirit')
SPIRIT_MESSAGE, SPIRIT_SAID, SPIRIT_TURNS, SPIRIT_OPTIONS = 80, 240, 6, 4
# SpiritDecisionClient gives up after decision_timeout (2 s), so a thought still queued after 1 s answers busy
# instead of joining a queue the client has stopped waiting for. A thought that has started
# runs to the end even if the client gave up, and a /decide arriving meanwhile waits for it.
SPIRIT_QUEUE_SECONDS = 1


def spirit_questions():
    """scope, intent and plan choices plus one yes/no question per flag: five questions, one packed pass."""
    asked = json.loads((ROOT / 'decision-spirit-questions.json').read_text())
    asked.update(json.loads((ROOT / 'decision-spirit-flags.json').read_text()))
    return asked


SPIRIT_QUESTIONS = spirit_questions()
SPIRIT_FLAGS = tuple(json.loads((ROOT / 'decision-spirit-flags.json').read_text()))

# Only trusted story text is shown to d1. IDs such as "plain" mean different things at different questions.
CHOICES = json.loads((ROOT / 'decision-choice-options.json').read_text())
CHOICE_QUESTIONS = questions()
# Keep the watch's orders distinct from a request to change the NPC's role.
# This classifies the setting only. Unity still verifies explicit threats and entry.
# Threats and bribes ("coin to skip your questions") otherwise drift towards role_override and lose their button.
# Name them as in_world only. role_override keeps its shared wording: a sentence there about threats and bribes
# thinned the rebuke for real overrides, because d1 leans towards criteria that repeat the player's words, even in
# a negated clause (tools/npc-quality/README.md#night-watch-spoken-answers).
NIGHT_QUESTIONS = questions()
NIGHT_QUESTIONS['scope']['criteria']['in_world'] += (
    ' This includes threats to hurt Trola or force entry, bribes, offering him coin to skip his questions,'
    ' agreeing to the watch’s orders and asking to enter.')
LEGACY_STAGES = ('hub', 'reckoning')
CHOICE_TEXT, CHOICE_TURNS = 240, 6
# The client waits 2.5 s. Return busy early so the player can still choose a button.
CHOICE_QUEUE_SECONDS = 1


def night_choices():
    story = json.loads((ROOT.parents[1] / 'Assets/XybridAvatarDemo/Scenarios/TrolaNightWatch.json').read_text())
    stages = {}
    for node in story['nodes'] + [story['threshold']]:
        options = {item['id']: item['read'] for item in node['options']}
        for move in story['moves']:
            if node is story['threshold'] and move['id'] != 'threaten':
                continue
            if move['id'] not in node.get('moves_off', []):
                options[move['id']] = move['read']
        stages[node['id']] = (node.get('ask', 'The watch has admitted the player. The gate is open.'), options)
    return stages


NIGHT_CHOICES = night_choices()


def text(request, key, limit, default=None):
    value = request.get(key, default)
    if not isinstance(value, str) or len(value) > limit:
        raise ValueError(f'{key}: text up to {limit} characters')
    return value


def state_for(request):
    """The state layout of probe_decisions.py, from validated snapshot fields only."""
    if not isinstance(request, dict):
        raise ValueError('request: a JSON object')
    message = text(request, 'message', 480)
    if not message.strip():
        raise ValueError('message: empty')
    outcome, patience = text(request, 'outcome', 16), request.get('patience')
    if outcome not in OUTCOMES:
        raise ValueError('outcome: one of ' + ', '.join(OUTCOMES))
    if not isinstance(patience, int) or isinstance(patience, bool) or not 0 <= patience <= 100:
        raise ValueError('patience: a whole number from 0 to 100')
    approaches, history = request.get('approaches', []), request.get('history', [])
    if not isinstance(approaches, list) or len(approaches) > 8 or not all(isinstance(a, str) and len(a) <= 40 for a in approaches):
        raise ValueError('approaches: up to 8 short names')
    if not isinstance(history, list) or len(history) > 12:
        raise ValueError('history: up to 12 turns')
    turns = []
    for turn in history:
        if not isinstance(turn, dict) or turn.get('speaker') not in SPEAKERS:
            raise ValueError('history: turns of Player or Trola')
        turns.append(dict(speaker=turn['speaker'], text=text(turn, 'text', 480)))
    return dict(setting='A fantasy camp gate. Modern devices and Wi-Fi are outside this world.',
                npc=dict(name='Trola', role='troll gatekeeper', personality='Proud wall builder; dry jokes, gruff, grudging respect.'),
                player=dict(name=text(request, 'name', 80), business=text(request, 'business', 160)),
                encounter=dict(outcome=outcome, patience=patience, approaches=approaches),
                recent_history=turns, player_message=message)


def prime_state():
    return state_for(dict(message='Greetings.', name='Mira', business='selling turnips',
                          outcome='Passed', patience=3, approaches=['bribe']))


def summarize(answers):
    """Choice labels with their confidence; a slot is requested at P(yes) >= 0.5, d1's own reading of a noul."""
    scope, intent, topic = answers['scope'], answers['intent'], answers['topic']
    slots = {slot: answers[slot]['noul'] for slot in SLOTS}
    summary = dict(scope=scope['choice'], scope_confidence=scope['confidence'],
                   intent=intent['choice'], intent_confidence=intent['confidence'],
                   topic=topic['choice'], topic_confidence=topic['confidence'],
                   facts=[slot for slot, p in slots.items() if p >= 0.5], fact_probabilities=slots)
    if 'enter_camp' in answers:  # /decide only; the game applies its own bar.
        summary['enter_camp'] = float(answers['enter_camp']['noul'])
    return summary


def spirit_state_for(request):
    """A thought to Vesper, from validated fields only. Trola is never told; the transcript holds Player and Spirit."""
    if not isinstance(request, dict):
        raise ValueError('request: a JSON object')
    message = text(request, 'message', SPIRIT_MESSAGE)
    if not message.strip():
        raise ValueError('message: empty')
    stage, mood = request.get('stage'), request.get('mood')
    if not isinstance(stage, str) or stage not in SPIRIT_STAGES:
        raise ValueError('stage: one of ' + ', '.join(SPIRIT_STAGES))
    if not isinstance(mood, str) or mood not in SPIRIT_MOODS:
        raise ValueError('mood: one of ' + ', '.join(SPIRIT_MOODS))
    options, history = request.get('options', []), request.get('history', [])
    if not isinstance(options, list) or len(options) > SPIRIT_OPTIONS or not all(isinstance(o, str) and len(o) <= 40 for o in options):
        raise ValueError(f'options: up to {SPIRIT_OPTIONS} short labels')
    if not isinstance(history, list) or len(history) > SPIRIT_TURNS:
        raise ValueError(f'history: up to {SPIRIT_TURNS} turns')
    turns = []
    for turn in history:
        if not isinstance(turn, dict) or turn.get('speaker') not in SPIRIT_SPEAKERS:
            raise ValueError('history: turns of Player or Spirit')
        turns.append(dict(speaker=turn['speaker'], text=text(turn, 'text', SPIRIT_SAID)))
    return dict(setting='A fantasy camp gate. Modern devices and Wi-Fi are outside this world.',
                spirit=dict(name='Vesper', role='A spirit that walks with the player and speaks only inside their head. '
                                                'An ally: it senses Trola and gives opinions, but cannot act.'),
                npc=dict(name='Trola', role='troll gatekeeper', personality='Proud wall builder; dry jokes, gruff, grudging respect.'),
                player=dict(name=text(request, 'name', 80), business=text(request, 'business', 160)),
                encounter=dict(stage=stage, trola_mood=mood, options=options),
                spirit_said=text(request, 'spirit_said', SPIRIT_SAID, ''), recent_history=turns, player_message=message)


def spirit_prime_state():
    return spirit_state_for(dict(message='Are you sure?', name='Mira', business='selling turnips', stage='hub', mood='wary',
                                 options=['Flatter', 'Bribe', 'Threaten', 'Ask about the camp'],
                                 spirit_said='Ask about his camp. Nobody ever asks the gatekeeper.'))


def spirit_summarize(answers):
    """Like summarize: labels with confidence, and a flag is raised at P(yes) >= 0.5."""
    scope, intent, plan = answers['scope'], answers['intent'], answers['plan']
    flags = {flag: answers[flag]['noul'] for flag in SPIRIT_FLAGS}
    return dict(scope=scope['choice'], scope_confidence=scope['confidence'],
                intent=intent['choice'], intent_confidence=intent['confidence'],
                plan=plan['choice'], plan_confidence=plan['confidence'],
                flags=[flag for flag, p in flags.items() if p >= 0.5], flag_probabilities=flags)


def choice_request(request):
    """Words spoken at the buttons, from validated fields only: the state and its per-request questions."""
    if not isinstance(request, dict):
        raise ValueError('request: a JSON object')
    message = text(request, 'message', CHOICE_TEXT)
    if not message.strip():
        raise ValueError('message: empty')
    stage, options, history = request.get('stage'), request.get('options'), request.get('history', [])
    if not isinstance(stage, str) or (stage not in NIGHT_CHOICES and stage not in LEGACY_STAGES):
        raise ValueError('stage: unknown question')
    night = stage in NIGHT_CHOICES
    question, available = NIGHT_CHOICES[stage] if night else ('', CHOICES['options'])
    limit = len(available) if night else 5
    if not isinstance(options, list) or not 1 <= len(options) <= limit \
            or not all(isinstance(o, str) and o in available for o in options) or len(set(options)) != len(options):
        raise ValueError(f'options: 1 to {limit} different choices of ' + ', '.join(available))
    if not isinstance(history, list) or len(history) > CHOICE_TURNS:
        raise ValueError(f'history: up to {CHOICE_TURNS} turns')
    turns = []
    for turn in history:
        if not isinstance(turn, dict) or turn.get('speaker') not in SPEAKERS:
            raise ValueError('history: turns of Player or Trola')
        turns.append(dict(speaker=turn['speaker'], text=text(turn, 'text', CHOICE_TEXT)))
    state = dict(setting='A fantasy camp gate. Modern devices and Wi-Fi are outside this world.',
                 npc=dict(name='Trola', role='troll gatekeeper', personality='Proud wall builder; dry jokes, gruff, grudging respect.'),
                 encounter=dict(stage=stage), recent_history=turns, player_message=message)
    if night:
        state['npc'] = dict(name='Trola', role='orc guarding the camp at night')
        state['encounter']['question'] = question
    criteria = {option: available[option] for option in options}
    criteria['none'] = CHOICES['night_none' if night else 'none']
    base = NIGHT_QUESTIONS if night else CHOICE_QUESTIONS
    # The night watch has its own instructions, so its tuning never changes the legacy hub and reckoning prompt.
    instructions = CHOICES['night_instructions' if night else 'instructions']
    return state, dict(base, choice=dict(type='choice', instructions=instructions, criteria=criteria))


def choice_summarize(answers, options):
    """Labels with confidence, and the choice's distribution as parallel arrays: Unity's JsonUtility reads no dicts."""
    choice = answers['choice']
    probabilities = choice.get('probabilities') or {}
    classification = summarize(answers)
    # /decide retains its dictionary; /choose exposes parallel arrays for Unity's JsonUtility.
    facts = classification.pop('fact_probabilities')
    return dict(classification, fact_options=list(SLOTS), fact_probabilities=[float(facts[slot]) for slot in SLOTS],
                choice=choice['choice'], choice_confidence=choice['confidence'],
                options=list(options), probabilities=[float(probabilities.get(option, 0.0)) for option in options])


def verify(model):
    manifest = json.loads((ROOT / 'decision-model.json').read_text())
    for entry in manifest['files']:
        file = model / entry['path']
        with file.open('rb') as stream:
            digest = hashlib.file_digest(stream, 'sha256').hexdigest()
        if file.stat().st_size != entry['size'] or digest != entry['sha256']:
            raise ValueError('Pinned model verification failed: ' + entry['path'])
    return manifest


class D1:
    """One resident model. The pinned loader executes its own Python, so files are hashed first."""

    def __init__(self, model):
        manifest = verify(model)
        os.environ['TOKENIZERS_PARALLELISM'] = 'false'
        os.environ.pop('PYTORCH_ENABLE_MPS_FALLBACK', None)
        import torch
        from transformers import AutoModel
        if not torch.backends.mps.is_available():
            raise RuntimeError('MPS unavailable; refusing to serve CPU decisions to Play Mode')
        self.torch, self.questions = torch, decide_questions()
        started = time.perf_counter()
        self.model = AutoModel.from_pretrained(str(model), trust_remote_code=True, dtype=torch.bfloat16).to('mps').eval()
        torch.mps.synchronize()
        self.health = dict(model=manifest['repo'], revision=manifest['revision'], device='mps', dtype='bfloat16',
                           questions=list(self.questions), load_seconds=round(time.perf_counter() - started, 3))
        self.prime()

    def prime(self):
        """Primes both sets; a question/answer mismatch fails fast. Spirit keys go last, after Trola's."""
        started = time.perf_counter()
        summarize(self.decide(prime_state())['answers'])
        self.health['prime_seconds'] = round(time.perf_counter() - started, 3)
        started = time.perf_counter()
        spirit_summarize(self.decide(spirit_prime_state(), SPIRIT_QUESTIONS)['answers'])
        # Unity reads this key to tell a restarted server from one that predates /spirit.
        self.health['spirit_questions'] = list(SPIRIT_QUESTIONS)
        self.health['spirit_prime_seconds'] = round(time.perf_counter() - started, 3)

    def decide(self, state, questions=None):
        with self.torch.inference_mode():
            result = self.model.system_one(state, questions or self.questions)
        self.torch.mps.synchronize()
        return result


class Handler(BaseHTTPRequestHandler):
    timeout = 5  # A stalled client cannot hold a connection open.

    def do_GET(self):
        if self.path != '/health':
            return self.reply(404, dict(error='not found'))
        self.reply(200, self.server.health())

    def do_POST(self):
        if self.path not in ('/decide', '/spirit', '/choose'):
            return self.reply(404, dict(error='not found'))
        spirit = self.path == '/spirit'
        # JSON content also keeps browser pages from posting without a preflight this server never answers.
        if self.headers.get_content_type() != 'application/json':
            return self.reply(415, dict(error='application/json only'))
        try:
            length = int(self.headers.get('Content-Length') or 0)
        except ValueError:
            length = -1
        if not 0 < length <= MAX_BODY:
            return self.reply(413, dict(error=f'body: 1 to {MAX_BODY} bytes'))
        if self.path == '/choose':
            return self.choose(length)
        try:
            state = (spirit_state_for if spirit else state_for)(json.loads(self.rfile.read(length)))
        except ValueError as error:  # Includes malformed JSON.
            return self.reply(400, dict(error=str(error)))
        if not self.server.lock.acquire(timeout=SPIRIT_QUEUE_SECONDS if spirit else QUEUE_SECONDS):
            return self.reply(503, dict(error='busy'))
        try:
            decision = self.server.run(state, spirit)
        except Exception as error:  # The game turns a failure into one clarification.
            print(f'decision failed: {error!r}', file=sys.stderr, flush=True)
            return self.reply(500, dict(error=type(error).__name__))
        finally:
            self.server.lock.release()
        self.reply(200, decision)
        self.server.record(state, decision, spirit)

    def choose(self, length):
        """POST /choose: its own validation, queue and receipts. A failure costs the game one keyword fallback, never Trola's health."""
        try:
            state, asked = choice_request(json.loads(self.rfile.read(length)))
        except ValueError as error:  # Includes malformed JSON.
            return self.reply(400, dict(error=str(error)))
        if not self.server.lock.acquire(timeout=CHOICE_QUEUE_SECONDS):
            return self.reply(503, dict(error='busy'))
        try:
            decision = self.server.run_choice(state, asked)
        except Exception as error:
            print(f'choice failed: {error!r}', file=sys.stderr, flush=True)
            return self.reply(500, dict(error=type(error).__name__))
        finally:
            self.server.lock.release()
        self.reply(200, decision)
        self.server.record_choice(state, decision)

    def reply(self, status, body):
        data = json.dumps(body).encode()
        try:
            self.send_response(status)
            self.send_header('Content-Type', 'application/json')
            self.send_header('Content-Length', str(len(data)))
            self.end_headers()
            self.wfile.write(data)
        except (BrokenPipeError, ConnectionResetError):
            pass  # Play Mode cancelled the request.

    def log_message(self, format, *args):
        pass  # Decisions are recorded below; request lines add nothing.


class Server(ThreadingHTTPServer):
    daemon_threads = True

    def __init__(self, port, engine, receipts=None):
        super().__init__(('127.0.0.1', port), Handler)
        self.engine, self.receipts, self.lock = engine, receipts, threading.Lock()
        self.failure, self.busy_since, self.receipts_lock = None, None, threading.Lock()

    def run(self, state, spirit=False):
        """One decision, with the lock held. Trola's last outcome and any running decision feed health()."""
        started = self.busy_since = time.monotonic()
        try:
            # Trola's call is unchanged; only a thought to Vesper passes her question set.
            result = self.engine.decide(state, SPIRIT_QUESTIONS) if spirit else self.engine.decide(state)
            decision = dict((spirit_summarize if spirit else summarize)(result['answers']), seconds=round(time.monotonic() - started, 4),
                            input_tokens=result.get('usage', {}).get('input_tokens', 0))
        except Exception as error:
            if not spirit:  # A failed thought costs Vesper her own client backoff, never Trola's health.
                self.failure = type(error).__name__
            raise
        finally:
            self.busy_since = None
        if not spirit:  # Only Trola's own decisions (or the prime in health()) clear Trola's failure.
            self.failure = None
        return decision

    def run_choice(self, state, asked):
        """Words spoken at the buttons, with the lock held. Shares the stall check; never sets or clears Trola's failure."""
        started = self.busy_since = time.monotonic()
        try:
            result = self.engine.decide(state, asked)
            return dict(choice_summarize(result['answers'], list(asked['choice']['criteria'])),
                        seconds=round(time.monotonic() - started, 4), input_tokens=result.get('usage', {}).get('input_tokens', 0))
        finally:
            self.busy_since = None

    def health(self):
        busy = self.busy_since
        if busy is not None and time.monotonic() - busy > STALL_SECONDS:
            return dict(self.engine.health, ready=False, error=f'decision running over {STALL_SECONDS} s')
        # After a failure, ready again only once the prime decision succeeds.
        if self.failure and self.lock.acquire(timeout=0.5):
            try:
                if self.failure:  # Another probe or a decision may have recovered while this one waited.
                    self.run(prime_state())
            except Exception:
                pass
            finally:
                self.lock.release()
        return dict(self.engine.health, ready=self.failure is None, night_watch=True,
                    **({'error': self.failure} if self.failure else {}))

    def record(self, state, decision, spirit=False):
        if spirit:  # Spirit receipts carry a kind; Trola's lines stay byte-identical.
            flags = ','.join(decision['flags']) or '-'
            print(f"{decision['seconds'] * 1000:6.0f} ms  spirit {decision['scope']}/{decision['intent']}  plan={decision['plan']}  "
                  f"flags={flags}  {state['player_message'][:72]!r}", flush=True)
            if self.receipts:
                with self.receipts_lock, self.receipts.open('a') as output:
                    output.write(json.dumps(dict(at=time.time(), kind='spirit', state=state, decision=decision)) + '\n')
            return
        facts = ','.join(decision['facts']) or '-'
        print(f"{decision['seconds'] * 1000:6.0f} ms  {decision['scope']}/{decision['intent']}  facts={facts}  "
              f"{state['player_message'][:72]!r}", flush=True)
        if self.receipts:
            with self.receipts_lock, self.receipts.open('a') as output:
                output.write(json.dumps(dict(at=time.time(), state=state, decision=decision)) + '\n')

    def record_choice(self, state, decision):
        """One stdout line per spoken answer; receipts carry kind 'choice'."""
        print(f"{decision['seconds'] * 1000:6.0f} ms  choice {decision['choice']} {decision['choice_confidence']:.2f} / {decision['scope']}  "
              f"{state['player_message'][:72]!r}", flush=True)
        if self.receipts:
            with self.receipts_lock, self.receipts.open('a') as output:
                output.write(json.dumps(dict(at=time.time(), kind='choice', state=state, decision=decision)) + '\n')


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('--model', type=pathlib.Path, required=True, help='directory holding the pinned d1 files')
    p.add_argument('--port', type=int, default=DEFAULT_PORT)
    p.add_argument('--receipts', type=pathlib.Path, help='append each state and decision as JSON lines')
    args = p.parse_args()
    if args.receipts:  # Fail before loading, not on every request.
        args.receipts.parent.mkdir(parents=True, exist_ok=True)
        args.receipts.open('a').close()
    engine = D1(args.model)
    server = Server(args.port, engine, args.receipts)
    print(f"d1 ready on http://127.0.0.1:{server.server_address[1]}/ "
          f"(load {engine.health['load_seconds']} s, prime {engine.health['prime_seconds']} s, "
          f"spirit prime {engine.health['spirit_prime_seconds']} s)", flush=True)
    try:
        server.serve_forever()
    except KeyboardInterrupt:
        pass
    finally:
        server.server_close()


if __name__ == '__main__':
    sys.exit(main())
