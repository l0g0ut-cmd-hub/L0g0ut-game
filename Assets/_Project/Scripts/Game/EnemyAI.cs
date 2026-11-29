using System.Collections.Generic;
using UnityEngine;

namespace BladePath
{
    /// <summary>
    /// Противник: держит дистанцию, обходит по кругу, атакует случайным ударом, после удара отступает.
    /// С каждым раундом злее: чаще бьёт и чаще ставит блок. Издалека кидает шар духа, после попадания дожимает серией.
    /// Вся «логика ударов» — те же SwingProfile, что и у игрока.
    /// </summary>
    public class EnemyAI : MonoBehaviour
    {
        public FighterController self, target;
        public bool aiEnabled = true;
        /// <summary>ИИ ведёт игрока (отладочный автобой): без фирменных приёмов врагов (дым, волна, залпы).</summary>
        public bool autoPlayer;
        [Range(0f, 1f)] public float aggression = 0.5f;
        /// <summary>Боец второй пары (соратник / его противник): без фирменных приёмов, накопления, удара духа и шаров;
        /// держится у anchor — подальше от основного боя.</summary>
        public bool sideFighter;
        public bool hasAnchor;
        public Vector3 anchor;
        /// <summary>Стоит в стороне и ждёт своей очереди (SideDuel ведёт его сам).</summary>
        public bool hold;

        float nextAttackAt, strafeUntil, retreatUntil, dashAt, blockUntil, energyAt;
        int lastSeenSwing = -1, parrySwing = -1;
        float punishAt, ballCheckAt, stanceAt;
        int lastBall;
        float strafeDir = 1f, strafeK = 0.25f;
        bool hooked;
        // серия (как у мечников Sekiro): 2–4 удара подряд из восстановления, каждый надо отбить; парирование её обрывает
        int feintSwing = -1;   // финт: замах обрывается на середине — ловит ранний блок/парирование, следом настоящий удар
        int stringLeft; AttackType stringLast; bool stringDelay; float stringPauseUntil, stringIdleAt = -1f;
        static readonly AttackType[] StringNext = { AttackType.Slash, AttackType.SlashBack, AttackType.Overhead, AttackType.Thrust };
        static readonly AttackType[] Pool = { AttackType.Overhead, AttackType.Overhead, AttackType.Slash, AttackType.SlashBack, AttackType.Thrust, AttackType.Rising, AttackType.LegSweep };
        static readonly AttackType[] Followups = { AttackType.Slash, AttackType.SlashBack, AttackType.Thrust, AttackType.Overhead };

        void Start() { nextAttackAt = Time.time + 2.2f; }

        // ---------------- чтение ударов игрока (2026-11-29, владелец: пункт 2) и характер врагов (пункт 3) ----------------
        // A1: быстрые удары (рез, укол) враг читает хуже, медленные (сверху, снизу, по ногам, в прыжке, натиск) — лучше;
        // A2: один и тот же удар трижды подряд — четвёртый встречает блоком почти наверняка;
        // A3: два быстрых подряд сбивают темп — следующий медленный читается хуже обычного.
        readonly AttackType[] seen = new AttackType[3]; int seenN; float lastQuickAt = -9f; int quickRun;
        float noReactUntil;             // окно после рывка кицунэ и серии разбойника: враг не успевает закрыться
        int hitsTaken; int hitsRound = -1;   // Кровавый они: злее с каждым попаданием (за раунд)
        float lastOwnHitAt = -9f;       // когда враг сам последний раз попал (асигару: промах сверху — клинок в земле)
        int heavySwing = -1; float heavyStart;
        AttackType playerLast = AttackType.Slash; bool playerLastSet;
        static bool Quick(AttackType t) { return t == AttackType.Slash || t == AttackType.SlashBack || t == AttackType.Thrust; }
        static string Who { get { return Ladder.Current.name; } }
        static bool Is(string n) { return Ladder.Current.name == n; }

        /// <summary>Доля шанса заметить замах игрока: по типу удара, по повтору и по темпу (A1–A3) и по характеру врага.</summary>
        float ReadMul(AttackType t)
        {
            bool q = Quick(t);
            float m = q ? 0.65f : 1.25f;                                                // A1
            int same = 0; for (int i = 0; i < seenN; i++) if (seen[i] == t) same++;
            if (seenN >= 3 && same >= 3) return 3f;                                     // A2: тот же удар в четвёртый раз — почти наверняка блок
            if (!q && quickRun >= 2 && Time.time - lastQuickAt < 1.6f) m *= 0.5f;      // A3: после двух быстрых медленный — окно
            if (Is("КРОВАВЫЙ ОНИ")) m *= Mathf.Max(0.5f, 1f - 0.07f * hitsTaken);      // Б3: злой они раскрывается
            if (Is("ПРОКЛЯТЫЙ СЁГУН") && Phase == 1) m *= 1.4f;                         // Б4: первая фаза — стойкая защита
            return m;
        }
        void NoteSwing(AttackType t)
        {
            seen[0] = seen[1]; seen[1] = seen[2]; seen[2] = t; seenN = Mathf.Min(3, seenN + 1);
            if (Quick(t)) { quickRun = Time.time - lastQuickAt < 1.6f ? quickRun + 1 : 1; lastQuickAt = Time.time; }
            playerLast = t; playerLastSet = true;
        }

        // ---------------- фирменные приёмы врагов «Пути» ----------------
        // Тень клана — уходит в дым и возникает за спиной; Кровавый они — бьёт по земле (волна, перепрыгнуть);
        // Проклятый сёгун — три фазы по меткам жизни: 2-я — залпы шаров духа, 3-я — ещё и уход в дым, быстрее и злее
        float vanishAt; int slamSwing = -1; bool slamDone; float volleyAt = -1f; int lastPhase = 1;
        int StageIdx { get { return Ladder.Index; } }
        int Phase { get { DuelManager dm = DuelManager.Instance; return dm == null ? 1 : 1 + Mathf.Max(0, dm.MaxMarks(self) - dm.Marks(self)); } }

        bool TryVanish(Vector3 dir)
        {
            if (Time.time < vanishAt || target == null) return false;
            vanishAt = Time.time + Random.Range(5f, 8f);
            if (Juice.Instance != null) Juice.Instance.SmokeVanish(self.transform.position);
            Vector3 back = target.transform.position - target.transform.forward * 0.95f;
            self.Teleport(back);
            if (Juice.Instance != null) Juice.Instance.SmokeVanish(self.transform.position);
            nextAttackAt = Time.time + Random.Range(0.38f, 0.5f);   // Б2: из дыма Тень всегда бьёт со спины — чуть дольше, чтобы успеть развернуться (можно предугадать)
            blockUntil = 0f;
            return true;
        }

        void Signatures(float dist, Vector3 dir, bool busy)
        {
            DuelManager dm = DuelManager.Instance;
            // удар по земле: волна на ударе тяжёлого «сверху»
            if (slamSwing >= 0 && self.weapon != null)
            {
                if (self.weapon.SwingId != slamSwing) slamSwing = -1;
                else if (!slamDone && self.weapon.Phase == SwingPhase.Strike && self.weapon.PhaseProgress > 0.5f)
                {
                    slamDone = true;
                    Vector3 at = self.transform.position + self.transform.forward * 1.0f;
                    if (Juice.Instance != null) Juice.Instance.Slam(at);
                    Vector3 d = target.transform.position - at; d.y = 0f;
                    if (d.magnitude < 2.6f && dm != null)
                    {
                        if (target.Grounded) dm.ForceHit(target, self, 9f, 32f, at);
                        else { target.AddKi(10f); dm.Announce("ПЕРЕПРЫГНУЛ!", new Color(0.5f, 0.95f, 1f)); }
                    }
                }
            }
            // сёгун: смена фазы — объявление и злость
            int ph = StageIdx == 3 ? Phase : 1;
            if (ph != lastPhase)
            {
                if (ph > lastPhase && dm != null) dm.Announce(ph == 2 ? "СЁГУН ПРИЗЫВАЕТ ДУХОВ" : "СЁГУН В ЯРОСТИ", new Color(1f, 0.8f, 0.3f), ph == 2 ? "шары духа залпами — сближайся" : "уходит в дым и бьёт со спины");
                lastPhase = ph;
            }
            // залп второго шара
            if (volleyAt > 0f && Time.time >= volleyAt && !busy) { volleyAt = -1f; self.Attack(AttackType.Energy); }
        }

        // накопление удара (узор на полу): они, сёгун со 2-й фазы, на высоких уровнях — все. Пока копит — стоит; прерви ударом,
        // иначе рывок и сокрушительный удар (со 2-й ступени блок не держит, на 3-й — волна, перепрыгни)
        float chargeAt = 6f, chargeStart, spaceUntil = -1f; int chargeGoal; bool chargeEarly; static bool chargeHinted;
        bool answering, answerChecked;   // копит навстречу накоплению игрока (встреча духа)
        bool Charge(float dist, bool busy)
        {
            ChargeSystem cs = ChargeSystem.Instance;
            if (cs == null) return false;
            if (cs.IsCharging(self))
            {
                int lv = cs.Level(self);
                float held = Time.time - chargeStart;
                // копил навстречу игроку: он отпустил — отпускаем сразу же (встреча духа)
                if (answering && lv >= 0 && target != null && !cs.IsCharging(target)) { answering = false; cs.Release(self, AttackType.Overhead); return true; }
                if (Is("ЯМАБУСИ") && !answering && dist < 1.5f && held > 0.3f) { cs.Cancel(self); if (DuelManager.Instance != null) DuelManager.Instance.Announce("НАКОПЛЕНИЕ СБИТО", new Color(0.7f, 0.85f, 1f)); chargeAt = Time.time + 4f; return false; }   // Б6: сближение сбивает накопление ямабуси
                if (lv >= chargeGoal || (chargeEarly && lv >= 0 && dist < 1.3f) || (lv >= 0 && held > 3.0f)) { answering = false; cs.Release(self, AttackType.Overhead); }
                else if (held > 3.4f) { answering = false; cs.Cancel(self); }
                return true;
            }
            // заряд есть не у всех и не всегда: слабые — только сильным противником на карте, остальные — по силе и уровню
            bool strongNode = Campaign.InFight && (Campaign.FightType == NodeType.Elite || Campaign.FightType == NodeType.Boss);
            // мастер (и автобой игрока со «воина») копит на любой ступени — раньше слабые ступени не копили до 4-го уровня
            bool can = StageIdx >= 2 || (StageIdx == 1 && Level >= 1) || strongNode || Level >= 3 || Diff >= 2 || (autoPlayer && Diff >= 1) || Is("ЯМАБУСИ");   // Б6: ямабуси копит всегда
            if (!can || busy || self.Ki < ChargeSystem.KiCost[0]) return false;
            // игрок копит — иногда копим навстречу (кто сильнее, тот и пробьёт)
            if (target != null && cs.IsCharging(target))
            {
                if (answerChecked) return false;
                answerChecked = true;
                if (dist > 4.5f || Random.value > 0.35f + 0.1f * Level) return false;
                int ag = Mathf.Clamp(Random.Range(0, 3), 0, ChargeSystem.Max);
                while (ag > 0 && self.Ki < ChargeSystem.KiCost[ag]) ag--;
                if (!cs.Begin(self)) return false;
                chargeStart = Time.time; chargeGoal = 9; chargeEarly = false; answering = true;
                return true;
            }
            answerChecked = false;
            if (Time.time < chargeAt || dist > 4.2f) return false;
            // копить можно только с дистанции, а бойцы держатся вплотную (1,15 м) — поэтому накопления не было вовсе:
            // решил копить — сперва отходит
            // отход — одна короткая попытка (≈1,2 с) и не к стене: раньше боец пятился без конца и вжимался в угол
            if (dist < 1.8f)
            {
                Vector3 sp = self.transform.position;
                bool wall = Mathf.Abs(sp.x) > self.arenaHalfWidth - 0.7f || sp.z > self.arenaBackDepth - 0.6f || sp.z < -self.arenaHalfDepth + 0.6f;
                if (spaceUntil < 0f) spaceUntil = Time.time + 1.2f;
                if (Time.time < spaceUntil && !wall)
                {
                    if (!busy && Time.time > dashAt && Random.value < 0.02f) { Vector3 away = sp - target.transform.position; away.y = 0f; self.Dash(XZ(away)); dashAt = Time.time + 2.5f; }
                    else if (Time.time > retreatUntil) retreatUntil = Time.time + 0.5f;
                    return false;
                }
                spaceUntil = -1f; chargeAt = Time.time + Random.Range(3f, 6f);   // места не нашлось — позже
                return false;
            }
            spaceUntil = -1f;
            if (Random.value > (Is("ЯМАБУСИ") ? 0.2f : 0.05f + 0.01f * Level)) return false;
            chargeAt = Time.time + Random.Range(6f, 10f) - Level * 0.6f;
            int goal = StageIdx == 2 ? (Random.value < 0.25f ? 3 : Random.value < 0.6f ? 2 : 1) : (StageIdx == 3 && Phase >= 3 ? 3 : StageIdx == 3 ? 2 : Random.Range(0, 2));   // ярость (IV) — они иногда, сёгун в 3-й фазе всегда
            if (Diff >= 2 || autoPlayer) { float gr = Random.value; goal = Mathf.Max(goal, gr < 0.4f ? 3 : gr < 0.75f ? 2 : 1); }   // мастер и автобой доходят и до ярости (IV)
            while (goal > 0 && self.Ki < ChargeSystem.KiCost[goal]) goal--;
            if (!cs.Begin(self)) return false;
            chargeStart = Time.time; chargeGoal = goal; chargeEarly = Random.value < 0.5f;
            DuelManager dm = DuelManager.Instance;
            if (!chargeHinted && dm != null) { chargeHinted = true; dm.Announce("ВРАГ КОПИТ СИЛУ", Ladder.Current.aura, "прерви ударом — или перепрыгни волну"); }
            return true;
        }

        void OnDestroy() { if (hooked && DuelManager.Instance != null) DuelManager.Instance.Damaged -= OnDamaged; }

        void OnDamaged(FighterController victim, float dmg)
        {
            // попал — дожимает серией; пропустил — чаще уходит в блок/отступление
            if (victim == target) lastOwnHitAt = Time.time;
            int rnd = DuelManager.Instance != null ? DuelManager.Instance.Round : 0;
            if (rnd != hitsRound) { hitsRound = rnd; hitsTaken = 0; }
            if (victim == self) hitsTaken++;
            if (victim == target && Random.value < 0.55f + 0.1f * Level) nextAttackAt = Time.time + Random.Range(0.18f, 0.35f);
            // Б3: они от боли не отступает, а злится; остальные после пропущенного удара чаще отходят
            if (victim == self && !Is("КРОВАВЫЙ ОНИ") && Random.value < 0.4f) retreatUntil = Time.time + 0.6f;
        }

        /// <summary>0 — ученик, 1 — воин, 2 — мастер. Хранится между запусками.</summary>
        public static int Difficulty
        {
            get { return PlayerPrefs.GetInt("ai_diff", 1); }
            set { PlayerPrefs.SetInt("ai_diff", Mathf.Clamp(value, 0, 2)); }
        }
        public static string DifficultyName { get { int d = Difficulty; return d == 0 ? "УЧЕНИК" : (d == 1 ? "ВОИН" : "МАСТЕР"); } }

        /// <summary>Сложность этого ИИ: своя (отладочный автобой игрока) или общая сложность врага.</summary>
        public int difficultyOverride = -1;
        int Diff { get { return difficultyOverride >= 0 ? difficultyOverride : Difficulty; } }
        int Level { get { int r = DuelManager.Instance != null ? DuelManager.Instance.Round - 1 : 0; return Mathf.Clamp(r + Diff - 1, 0, 4); } }

        static Vector2 XZ(Vector3 v) { return new Vector2(v.x, v.z); }

        void Update()
        {
            if (!hooked && DuelManager.Instance != null) { DuelManager.Instance.Damaged += OnDamaged; hooked = true; }
            if (self != null && (self.Stunned || self.Dead)) stringLeft = 0;   // оглушён (сломлено равновесие, микири) — серия сорвана
            if (self != null) self.InString = stringLeft > 0;
            if (!aiEnabled || hold || self == null || target == null || !self.CanAct) return;
            if (target.Dead) return;
            if (DuelManager.Instance != null && (DuelManager.Instance.State != DuelState.Fighting || DuelManager.Instance.Paused)) return;   // под паузой ИИ не думает
            if (DuelManager.Instance != null && DuelManager.Instance.Round == 1 && lastPhase > 1 && Phase == 1) lastPhase = 1;   // новый матч

            float agg = Mathf.Clamp01(aggression - 0.2f + 0.2f * Diff + 0.12f * Mathf.Max(0, Level) + Ladder.Current.aggr
                + (!sideFighter && DuelManager.Instance != null && DuelManager.Instance.EnemyEnraged ? 0.25f : 0f)   // ярость на последней трети здоровья
                + (Is("КРОВАВЫЙ ОНИ") ? Mathf.Min(0.4f, 0.08f * hitsTaken) : 0f)); // Б3: каждое попадание по они — злее
            Vector3 to = target.transform.position - self.transform.position; to.y = 0f;
            float dist = to.magnitude;
            Vector3 dir = dist > 1e-3f ? to / dist : Vector3.right;
            Vector3 side = new Vector3(-dir.z, 0f, dir.x);
            bool busy = self.weapon != null && self.weapon.Phase != SwingPhase.Idle;
            bool plain = sideFighter || (DuelManager.Instance != null && DuelManager.Instance.FoeStandIn && self == DuelManager.Instance.enemy);   // приспешник вместо врага — без фирменного
            if (!autoPlayer && !plain) Signatures(dist, dir, busy);
            if (!plain && Charge(dist, busy)) return;
            bool canVanish = !plain && (StageIdx == 1 || (StageIdx == 3 && Phase >= 3));

            // кружение — эпизодами, а не постоянно: чаще бойцы держат линию и сходятся (раньше вечно ходили по кругу)
            if (Time.time > strafeUntil)
            {
                strafeUntil = Time.time + Random.Range(0.8f, 1.8f);
                strafeDir = Random.value < 0.5f ? -1f : 1f;
                strafeK = Random.value < 0.25f ? Random.Range(0.12f, 0.22f) : 0f;   // кружили слишком часто
            }
            // уводит в глубину арены (к ступеням храма или к камере) — обходим в сторону центра
            {
                Vector3 sp = self.transform.position, sd = side * strafeDir;
                float rz = hasAnchor ? sp.z - anchor.z : sp.z;
                if (Mathf.Abs(rz) > (hasAnchor ? 0.5f : 1.1f) && sd.z * rz > 0f) strafeDir = -strafeDir;
            }

            // стойки (камаэ): между схватками враг перехватывает меч — хассо (рубит сверху и наискось), вакигамаэ (снизу, по ногам, укол);
            // Они любит хассо, Тень — вакигамаэ; ученик почти всегда в тюдан
            if (!busy && self.weapon != null && Time.time >= stanceAt && stringLeft <= 0)
            {
                stanceAt = Time.time + Random.Range(4f, 8f);
                float pH = 0.16f + Ladder.Current.heavyBias * 0.5f, pW = 0.12f + Ladder.Current.dashBias * 0.5f;
                if (Level < 1) { pH *= 0.4f; pW *= 0.4f; }
                float r = Random.value;
                int ns = r < pH ? 1 : (r < pH + pW ? 2 : 0);
                if (ns != self.weapon.stance && Juice.Instance != null) Juice.Instance.Regrip();
                self.weapon.stance = ns;
            }

            if (feintSwing >= 0 && self.weapon != null)
            {
                if (self.weapon.SwingId != feintSwing || self.weapon.Phase != SwingPhase.Windup) feintSwing = -1;
                else if (self.weapon.PhaseProgress > 0.55f)
                {
                    feintSwing = -1;
                    self.weapon.ResetState();
                    nextAttackAt = Time.time + Random.Range(0.22f, 0.4f);   // настоящий удар — почти сразу
                    return;
                }
            }

            // продолжение серии: рубящие чередуют сторону; последний удар мастер иногда придерживает (ломает ритм)
            if (stringLeft > 0 && self.weapon != null)
            {
                if (dist > 1.9f || target.Dead) stringLeft = 0;
                else
                {
                    bool last = stringLeft == 1;
                    if (last && stringDelay && self.weapon.Phase == SwingPhase.Recovery) { if (stringPauseUntil <= 0f) stringPauseUntil = Time.time + Random.Range(0.25f, 0.4f); }
                    bool ready = !(last && stringDelay) || (stringPauseUntil > 0f && Time.time >= stringPauseUntil);
                    // клинок отбит (сразу стойка) — короткая пауза, иначе следующий удар без зазора
                    bool idle = self.weapon.Phase == SwingPhase.Idle;
                    if (!idle) stringIdleAt = -1f; else if (stringIdleAt < 0f) stringIdleAt = Time.time;
                    if (idle && Time.time - stringIdleAt < 0.14f) ready = false;
                    if (ready && (self.weapon.Phase == SwingPhase.Recovery || self.weapon.Phase == SwingPhase.Idle))
                    {
                        AttackType t = stringLast == AttackType.Slash ? AttackType.SlashBack : stringLast == AttackType.SlashBack ? AttackType.Slash : StringNext[Random.Range(0, StringNext.Length)];
                        if (last && Random.value < 0.4f && !Is("ЛЕСНОЙ РАЗБОЙНИК")) t = Random.value < 0.5f ? AttackType.Overhead : AttackType.Thrust;   // тяжёлый финал (у разбойника — только быстрые)
                        if (dist > 1.4f) self.SetMoveVector(new Vector2(dir.x, dir.z));   // догоняет отступающего
                        if (self.Chain(t))
                        {
                            stringLast = t; stringLeft--; stringPauseUntil = 0f; self.InString = stringLeft > 0;
                            nextAttackAt = Time.time + Mathf.Lerp(2.6f, 1.2f, agg) + Random.Range(0f, 0.6f);
                            return;
                        }
                    }
                    if (self.weapon.Phase != SwingPhase.Idle) { self.SetMoveVector(Vector2.zero); return; }
                }
            }

            // равновесие игрока сломлено — добить (опытный враг не упускает)
            if (target.PostureBroken && !busy && dist < 1.7f && Random.value < 0.25f + 0.2f * Level)
            {
                if (dist > 1.2f) self.SetMoveVector(new Vector2(dir.x, dir.z));
                else if (self.Attack(AttackType.Thrust)) { nextAttackAt = Time.time + 0.8f; return; }
            }
            // своё равновесие на исходе — не лезть под удар: больше блока и отхода
            if (self.Posture01 > 0.7f && Time.time > retreatUntil && Random.value < 0.02f) retreatUntil = Time.time + 0.8f;

            // реакция на замах игрока: блок или уход рывком
            WeaponController pw = target.weapon;
            if (pw != null && pw.Phase == SwingPhase.Windup && pw.SwingId != lastSeenSwing && dist < 1.8f && !busy)
            {
                lastSeenSwing = pw.SwingId;
                AttackType pt = pw.CurrentProfile != null ? pw.CurrentProfile.type : AttackType.Slash;
                float read = ReadMul(pt);
                NoteSwing(pt);
                if (Time.time < noReactUntil) read = 0f;   // окно (после рывка кицунэ, после серии разбойника)
                float r = Random.value;
                bool hermit = Is("ОТШЕЛЬНИК");
                if (hermit) { r = Random.value * 0.9f; read = 1f; }   // Б10: отшельник отвечает как попало — не угадать
                // Тень (и сёгун в 3-й фазе): вместо блока — в дым и за спину
                if (canVanish && Random.value < 0.3f + 0.08f * Level && TryVanish(dir)) return;
                if (r < Mathf.Min(0.95f, (0.32f + 0.1f * Level) * read))
                {
                    // мастер ставит блок в последний миг — это парирование
                    if (Level >= 2 && Random.value < 0.35f + 0.1f * Level) parrySwing = pw.SwingId;
                    else blockUntil = Time.time + Random.Range(0.45f, 0.75f);
                }
                // рывок прочь — реже (два ИИ вечно уходили друг от друга рывками и кружили); мастер отвечает встречным уколом
                else if (r < Mathf.Min(0.95f, (0.32f + 0.1f * Level) * read) + 0.12f + Ladder.Current.dashBias && Time.time > dashAt && Time.time >= noReactUntil) { self.Dash(XZ(-dir + side * strafeDir)); dashAt = Time.time + 2.2f; }
                else if (Level >= 2 && dist < 1.4f && Random.value < 0.5f && self.Attack(AttackType.Thrust)) { nextAttackAt = Time.time + 0.6f; return; }
            }
            if (pw != null && parrySwing == pw.SwingId && pw.Phase == SwingPhase.Strike) { parrySwing = -1; blockUntil = Time.time + 0.35f; }
            if (Time.time < blockUntil && !busy) self.SetBlock(true);

            // игрок пьёт из тыквы — опытный враг наказывает: сближается и бьёт, пока клинок у того опущен
            if (target.Drinking && !busy && Time.time >= punishAt && Random.value < 0.25f + 0.15f * Level)
            {
                punishAt = Time.time + 0.9f;
                if (dist > 1.35f) self.SetMoveVector(new Vector2(dir.x, dir.z));
                else if (self.Attack(Random.value < 0.5f ? AttackType.Thrust : AttackType.Overhead)) { nextAttackAt = Time.time + 0.7f; return; }
            }
            // наказание за промах: игрок восстанавливается после удара рядом — бьём сразу
            if (pw != null && pw.Phase == SwingPhase.Recovery && dist < 1.4f && !busy && Time.time >= punishAt && Random.value < 0.35f + 0.1f * Level)
            {
                punishAt = Time.time + 1.2f;
                if (self.Attack(Random.value < 0.5f ? AttackType.Thrust : AttackType.Slash)) { nextAttackAt = Time.time + 0.6f; return; }
            }

            Vector3 mv = Vector3.zero;
            float want = !plain && Is("ЯМАБУСИ") && !self.KiFull ? 2.4f : 1.15f;   // Б6: ямабуси держит дистанцию, пока копит дух
            if (Time.time < retreatUntil) mv = -dir * 0.9f + side * strafeDir * 0.3f;
            else if (!busy)
            {
                if (dist > want + 0.35f) mv = dir;
                else if (dist < want - 0.35f) mv = -dir * 0.6f;
                mv += side * strafeDir * strafeK;
                if (hasAnchor)
                {
                    // вторая пара: держимся своего места — в стороне от основного боя
                    Vector3 ta = anchor - self.transform.position; ta.y = 0f;
                    float ma = ta.magnitude;
                    if (ma > 0.4f) mv += ta / ma * Mathf.Clamp01((ma - 0.4f) / 0.6f) * 1.0f;   // держится своего угла крепче — не заходит в основной бой
                }
                else
                {
                    // держимся ближе к центру площадки по глубине
                    float z = self.transform.position.z;
                    if (Mathf.Abs(z) > 0.9f) mv += new Vector3(0f, 0f, -Mathf.Sign(z) * Mathf.Clamp01((Mathf.Abs(z) - 0.9f) / 0.8f) * 0.45f);
                }
            }
            self.SetMoveVector(new Vector2(mv.x, mv.z));

            // летит шар игрока: отбить клинком (опытный враг) или уйти рывком
            if (!busy && Time.time >= ballCheckAt)
            {
                ballCheckAt = Time.time + 0.08f;
                IReadOnlyList<EnergyProjectile> balls = EnergyProjectile.Active;
                for (int bi = 0; bi < balls.Count; bi++)
                {
                    EnergyProjectile e = balls[bi];
                    if (e == null) continue;
                    if (e.owner != target || e.GetInstanceID() == lastBall) continue;
                    Vector3 rel = self.transform.position + Vector3.up * 1.1f - e.transform.position;
                    float closing = Vector3.Dot(rel.normalized, e.velocity.normalized);
                    if (closing < 0.7f || rel.magnitude > 1.6f) continue;
                    lastBall = e.GetInstanceID();
                    float r = Random.value;
                    if (r < 0.15f + 0.15f * Level) { if (self.Attack(AttackType.Slash)) return; }
                    else if (r < 0.45f + 0.1f * Level && Time.time > dashAt) { self.Dash(XZ(side * strafeDir)); dashAt = Time.time + 1.2f; return; }
                    else blockUntil = Time.time + 0.4f;
                }
            }

            // супер-удар при полном духе
            if (!sideFighter && !busy && self.KiFull && dist < 2.8f && Random.value < 0.02f + 0.01f * Level && DuelManager.Instance != null && DuelManager.Instance.TrySuper(self)) return;

            // шар духа издалека
            bool volley = !plain && StageIdx == 3 && Phase >= 2;
            if (!sideFighter && !busy && dist > (volley ? 1.8f : 2.2f) && self.CanEnergy && Time.time >= energyAt && Time.time >= blockUntil)
            {
                energyAt = Time.time + (volley ? Random.Range(1.4f, 2.8f) : Random.Range(2.5f, 5f));
                if (Random.value < (volley ? 0.85f : 0.6f) && self.Attack(AttackType.Energy))
                {
                    if (volley && Random.value < 0.6f) volleyAt = Time.time + 0.55f;   // второй шар следом
                    return;
                }
            }
            // Тень издалека иногда сама уходит в дым к игроку
            if (canVanish && !busy && dist > 2.4f && Random.value < 0.006f && TryVanish(dir)) return;

            // мастер, отбив удар, сразу отвечает (раньше стоял в блоке до конца таймера и не нападал)
            if (Level >= 2 && pw != null && pw.Phase == SwingPhase.Recovery && Time.time < blockUntil && dist < 1.4f) blockUntil = 0f;
            // Б9: алый самурай — каждый удар в его блок встречает ответным ударом (бить по блоку бесполезно — жди его атаку)
            if (!plain && Is("АЛЫЙ САМУРАЙ") && pw != null && pw.Phase == SwingPhase.Recovery && Time.time < blockUntil && dist < 1.6f && !busy)
            {
                blockUntil = 0f;
                if (self.Attack(Random.value < 0.6f ? AttackType.Thrust : AttackType.Slash)) { nextAttackAt = Time.time + 0.8f; return; }
            }
            // Б7: асигару — промахнулся ударом сверху: клинок в земле, долго поднимает (окно)
            if (!plain && Is("АСИГАРУ-ДЕЗЕРТИР") && self.weapon != null)
            {
                bool heavy = self.weapon.CurrentProfile != null && self.weapon.CurrentProfile.type == AttackType.Overhead;
                if (heavy && self.weapon.SwingId != heavySwing) { heavySwing = self.weapon.SwingId; heavyStart = Time.time; }
                if (heavy && heavySwing == self.weapon.SwingId && self.weapon.Phase == SwingPhase.Recovery && lastOwnHitAt < heavyStart)
                {
                    heavySwing = -2;
                    self.weapon.Down(1.1f); self.Stun(0.9f); nextAttackAt = Time.time + 1.4f; blockUntil = 0f; noReactUntil = Time.time + 1.1f;
                    if (DuelManager.Instance != null) DuelManager.Instance.Announce("КЛИНОК В ЗЕМЛЕ", new Color(0.95f, 0.85f, 0.55f));
                }
            }
            // Б8: кицунэ — рывком в сторону и удар с фланга; сразу после рывка — окно (не успевает закрыться)
            if (!plain && Is("МАСКА КИЦУНЭ") && !busy && dist < 2.0f && dist > 0.9f && Time.time > dashAt && Time.time >= nextAttackAt - 0.3f && Random.value < 0.04f)
            {
                self.Dash(XZ(side * strafeDir + dir * 0.35f)); dashAt = Time.time + 2.4f;
                nextAttackAt = Time.time + 0.35f; noReactUntil = Time.time + 0.45f; blockUntil = 0f;
                return;
            }
            if (!busy && Time.time >= nextAttackAt && Time.time >= blockUntil && dist < 1.35f)
            {
                bool quick = Time.time - nextAttackAt < 0.4f && DuelManager.Instance != null && DuelManager.Instance.Combo(self) > 0 && DuelManager.Instance.ComboAge(self) < 1.2f;
                AttackType t = quick ? Followups[Random.Range(0, Followups.Length)] : Pool[Random.Range(0, Pool.Length)];
                if (!quick && !plain && Random.value < Ladder.Current.heavyBias) t = AttackType.Overhead;   // Они любит рубить сверху
                if (!quick && !plain && Is("ПРОКЛЯТЫЙ СЁГУН") && Phase == 2 && Random.value < 0.6f) t = AttackType.Overhead;   // Б4: вторая фаза — тяжёлые сверху
                if (!quick && !plain && Is("СТАРШИЙ УЧЕНИК") && playerLastSet && Random.value < 0.7f) t = playerLast;           // Б10: ученик повторяет твой удар
                if (!quick && !plain && Is("ЛЕСНОЙ РАЗБОЙНИК")) t = Random.value < 0.5f ? AttackType.Slash : AttackType.SlashBack; // Б5: серия быстрых резов
                // из стойки — её удары (по стойке их можно прочитать заранее)
                int stc = self.weapon != null ? self.weapon.stance : 0;
                if (!quick && stc == 1 && Random.value < 0.75f) t = Random.value < 0.6f ? AttackType.Overhead : AttackType.Slash;
                else if (!quick && stc == 2 && Random.value < 0.75f) { float q = Random.value; t = q < 0.4f ? AttackType.Rising : (q < 0.7f ? AttackType.LegSweep : AttackType.Thrust); }
                // опасная атака (危): с уровня «воин», не в серии
                bool peril = !quick && Level >= 1 && Random.value < 0.10f + 0.04f * Level;
                if (peril) { float pr = Random.value; t = pr < 0.45f ? AttackType.Thrust : (pr < 0.75f || Level < 2 ? AttackType.LegSweep : AttackType.Charge); }   // натиск — с уровня 2
                // они: тяжёлое «сверху» — удар по земле с волной (危: перепрыгни)
                bool slam = !plain && StageIdx == 2 && !quick && !peril && t == AttackType.Overhead && Random.value < 0.5f;
                if (self.Attack(t, peril))
                {
                    if (slam && self.weapon != null && DuelManager.Instance != null)
                    {
                        slamSwing = self.weapon.SwingId; slamDone = false;
                        DuelManager.Instance.PerilAt[self] = Time.unscaledTime;   // знак 危 над головой
                    }
                    if (self.weapon != null && Random.value < 0.65f) { self.weapon.stance = 0; stanceAt = Time.time + Random.Range(2f, 5f); }   // после удара — обычно назад в тюдан
                    nextAttackAt = Time.time + Mathf.Lerp(1.9f, 0.5f, agg) + Random.Range(0f, 0.45f);   // было 2,4…0,8 + 0,7: бил редко
                    // серия: с уровня «воин», не после опасной атаки и не шаром
                    bool bandit = !plain && !peril && Is("ЛЕСНОЙ РАЗБОЙНИК");
                    bool shogun3 = !plain && Is("ПРОКЛЯТЫЙ СЁГУН") && Phase >= 3;
                    if (bandit)
                    {   // Б5: разбойник — всегда серия из трёх быстрых, после неё полсекунды открыт
                        stringLeft = 2; stringLast = t; stringDelay = false; stringPauseUntil = 0f; self.InString = true;
                        noReactUntil = Time.time + 1.6f;   // серия ~1,1 с + окно 0,5 с
                    }
                    else if (!peril && !quick && t != AttackType.Energy && (shogun3 ? Random.value < 0.6f : Level >= 1 && Random.value < 0.18f + 0.08f * Level))
                    {
                        stringLeft = 1 + Random.Range(0, Level >= 2 || shogun3 ? 3 : 2);   // Б4: третья фаза сёгуна — быстрые серии
                        stringLast = t; stringDelay = Level >= 3 && Random.value < 0.35f; stringPauseUntil = 0f; self.InString = true;
                    }
                    else if (!peril && !quick && t != AttackType.Energy && (StageIdx == 1 ? Level >= 1 && Random.value < 0.25f : Level >= 2 && Random.value < 0.08f * (Level - 1))) feintSwing = self.weapon.SwingId;   // Тень — мастер финтов
                    else if (Random.value < 0.3f - 0.08f * Level) retreatUntil = Time.time + 0.7f;
                }
            }
            if (!busy && dist < 1.0f && Time.time > dashAt && Random.value < 0.01f) { self.Dash(XZ(-dir + side * strafeDir)); dashAt = Time.time + 2f; }
        }
    }
}
