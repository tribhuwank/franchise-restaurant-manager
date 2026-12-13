import { useCallback, useState } from 'react';
import { Alert, Linking, Modal, Pressable, ScrollView, StyleSheet, Text, View } from 'react-native';
import { useFocusEffect } from 'expo-router';
import { Btn } from '@/components/screen';
import { api, type CourseToTake, type MyCourse, type QuizResult, type TeamTraining } from '@/lib/api';
import { useT } from '@/lib/i18n';
import { useOutlet } from '@/lib/outlet';
import { useSession } from '@/lib/session';
import { useColors } from '@/lib/theme';

const err = (e: unknown) => (e instanceof Error ? e.message : String(e));
const ICON: Record<MyCourse['status'], string> = { NotStarted: '⬜', Failed: '🔁', Done: '✅', DueSoon: '⏰', Expired: '⚠️' };

/** My training courses (and, for a manager, how the team is doing), on the Rota tab. */
export function TrainingCard() {
  const c = useColors();
  const { t } = useT();
  const { user } = useSession();
  const { outlet } = useOutlet();
  const [courses, setCourses] = useState<MyCourse[] | null>(null);
  const [team, setTeam] = useState<TeamTraining | null>(null);
  const [showTeam, setShowTeam] = useState(false);
  const [open, setOpen] = useState<CourseToTake | null>(null);
  const manager = user?.role === 'Manager';
  const load = useCallback(() => {
    api.myTraining().then(setCourses).catch(() => setCourses(null));
    if (manager && outlet) api.teamTraining(outlet.id).then(setTeam).catch(() => setTeam(null));
  }, [manager, outlet]);
  useFocusEffect(load);
  if (!courses || courses.length === 0) return null;

  const status = (x: MyCourse) => x.status === 'Done' ? (x.validUntil ? t('Passed · valid until {date}', { date: x.validUntil }) : t('Passed'))
    : x.status === 'DueSoon' ? t('Take again by {date}', { date: x.validUntil ?? '' })
    : x.status === 'Expired' ? t('Expired · take it again')
    : x.status === 'Failed' ? t('Not passed yet ({score}%)', { score: x.lastScore ?? 0 })
    : t('{n} lessons · {q} questions', { n: x.lessons, q: x.questions });
  const todo = courses.filter(x => x.status !== 'Done').length;

  return (
    <View style={[s.card, { backgroundColor: c.card, borderColor: c.line }]}>
      <Text style={[s.h, { color: c.ink }]}>{t('Training')}{todo ? ` · ${t('{n} to do', { n: todo })}` : ' ✓'}</Text>
      {courses.map(x => (
        <View key={x.id} style={s.between}>
          <View style={{ flex: 1 }}>
            <Text style={{ color: c.ink, fontWeight: '600' }}>{ICON[x.status]} {x.title}{x.required ? '' : ` (${t('optional')})`}</Text>
            <Text style={{ color: x.status === 'Expired' || x.status === 'DueSoon' ? c.bad : c.mute, fontSize: 13 }}>{status(x)}</Text>
          </View>
          <Btn small primary={x.status !== 'Done'} label={x.status === 'Done' ? t('Review') : x.status === 'NotStarted' ? t('Start') : t('Retake')}
            onPress={() => api.course(x.id).then(setOpen).catch(e => Alert.alert(t('Not loaded'), err(e)))} />
        </View>
      ))}
      {manager && team && (
        <>
          <Pressable onPress={() => setShowTeam(v => !v)} accessibilityRole="button" style={s.between}>
            <Text style={{ color: c.ink, fontWeight: '700', flex: 1 }}>
              {t('Team: {done} of {total} required courses up to date', { done: team.requiredDone, total: team.requiredTotal })}
              {team.expired ? ` · ${t('{n} expired', { n: team.expired })}` : ''}
            </Text>
            <Text style={{ color: c.red }}>{showTeam ? '▲' : '▼'}</Text>
          </Pressable>
          {showTeam && team.peopleRows.map(p => {
            const missing = p.courses.filter(x => x.status !== 'Done' && x.status !== 'DueSoon' && team.courses.find(k => k.id === x.courseId)?.required);
            return (
              <Text key={p.userId} style={{ color: missing.length ? c.ink : c.mute }}>
                {missing.length ? '• ' : '✓ '}{p.name}: {p.requiredDone}/{p.requiredTotal}
                {missing.length ? ` · ${missing.map(m => team.courses.find(k => k.id === m.courseId)?.title).join(', ')}` : ''}
              </Text>
            );
          })}
        </>
      )}
      {open && <CourseSheet course={open} onClose={() => { setOpen(null); load(); }} />}
    </View>
  );
}

/** Lessons one page at a time, then the quiz, then the result. */
function CourseSheet({ course, onClose }: { course: CourseToTake; onClose: () => void }) {
  const c = useColors();
  const { t } = useT();
  const [page, setPage] = useState(0);
  const [answers, setAnswers] = useState<(number | null)[]>(() => course.quiz.map(() => null));
  const [result, setResult] = useState<QuizResult | null>(null);
  const [busy, setBusy] = useState(false);
  const lessons = course.lessons.length;
  const inQuiz = page >= lessons;
  const lesson = course.lessons[page];

  const submit = async () => {
    setBusy(true);
    try { setResult(await api.submitQuiz(course.id, answers.map(a => a ?? -1))); } catch (e) { Alert.alert(t('Not saved'), err(e)); }
    setBusy(false);
  };
  const retake = () => { setResult(null); setAnswers(course.quiz.map(() => null)); setPage(0); };

  return (
    <Modal animationType="slide" presentationStyle="pageSheet" onRequestClose={onClose}>
      <ScrollView style={{ backgroundColor: c.bg }} contentContainerStyle={{ padding: 20, gap: 12, paddingBottom: 80 }}>
        <View style={s.between}>
          <Text style={{ color: c.ink, fontSize: 22, fontWeight: '800', flex: 1 }}>{course.title}</Text>
          <Text onPress={onClose} accessibilityRole="button" style={{ color: c.red, fontSize: 16, fontWeight: '600' }}>{t('Close')}</Text>
        </View>
        <View style={s.dots}>
          {[...course.lessons.map((_, i) => i), lessons].map(i => (
            <View key={i} style={[s.dot, { backgroundColor: i <= page ? c.red : c.line, flex: i === lessons ? 2 : 1 }]} />
          ))}
        </View>

        {!inQuiz && lesson && <>
          <Text style={{ color: c.mute }}>{t('Lesson {n} of {total}', { n: page + 1, total: lessons })}</Text>
          <Text style={{ color: c.ink, fontSize: 19, fontWeight: '700' }}>{lesson.title}</Text>
          <Text style={{ color: c.ink, fontSize: 16, lineHeight: 24 }}>{lesson.text}</Text>
          {lesson.videoUrl && <Btn label={`▶ ${t('Watch the video')}`} onPress={() => Linking.openURL(lesson.videoUrl!)} />}
          <View style={s.row}>
            {page > 0 && <Btn label={t('Back')} onPress={() => setPage(page - 1)} />}
            <View style={{ flex: 1 }} />
            <Btn primary label={page + 1 < lessons ? t('Next') : t('Start the quiz')} onPress={() => setPage(page + 1)} />
          </View>
        </>}

        {inQuiz && !result && <>
          <Text style={{ color: c.mute }}>{t('Quiz · pass mark {n}%', { n: course.passPercent })}</Text>
          {course.quiz.map(q => (
            <View key={q.index} style={[s.q, { borderColor: c.line, backgroundColor: c.card }]}>
              <Text style={{ color: c.ink, fontWeight: '700' }}>{q.index + 1}. {q.text}</Text>
              {q.options.map((o, i) => {
                const on = answers[q.index] === i;
                return (
                  <Pressable key={i} accessibilityRole="radio" accessibilityState={{ selected: on }} onPress={() => setAnswers(a => a.map((v, k) => (k === q.index ? i : v)))}
                    style={[s.opt, { borderColor: on ? c.red : c.line, backgroundColor: on ? c.soft : c.bg }]}>
                    <Text style={{ color: c.ink }}>{on ? '◉' : '○'}  {o}</Text>
                  </Pressable>
                );
              })}
            </View>
          ))}
          <View style={s.row}>
            <Btn label={t('Back')} onPress={() => setPage(lessons - 1)} />
            <View style={{ flex: 1 }} />
            <Btn primary label={busy ? '…' : t('Check my answers')} onPress={submit} disabled={busy || answers.some(a => a === null)} />
          </View>
        </>}

        {result && <>
          <Text style={{ color: result.passed ? c.ok : c.bad, fontSize: 40, fontWeight: '800', textAlign: 'center' }}>{result.score}%</Text>
          <Text style={{ color: c.ink, fontSize: 18, fontWeight: '700', textAlign: 'center' }}>
            {result.passed ? t('Passed. Well done!') : t('Not passed. You need {n}%.', { n: result.passPercent })}
          </Text>
          {result.status.validUntil && result.passed && <Text style={{ color: c.mute, textAlign: 'center' }}>{t('Valid until {date}', { date: result.status.validUntil })}</Text>}
          {course.quiz.map(q => {
            const wrong = result.wrong.includes(q.index);
            return (
              <View key={q.index} style={[s.q, { borderColor: wrong ? c.bad : c.ok, backgroundColor: c.card }]}>
                <Text style={{ color: c.ink, fontWeight: '700' }}>{wrong ? '✗' : '✓'} {q.text}</Text>
                <Text style={{ color: c.mute }}>{t('Your answer')}: {q.options[answers[q.index] ?? 0]}</Text>
                {wrong && result.correct && <Text style={{ color: c.ok }}>{t('Right answer')}: {q.options[result.correct[q.index]]}</Text>}
              </View>
            );
          })}
          {!result.passed && <Text style={{ color: c.mute }}>{t('Read the lessons again, then retake the quiz.')}</Text>}
          {result.passed ? <Btn primary label={t('Done')} onPress={onClose} /> : <Btn primary label={t('Retake')} onPress={retake} />}
        </>}
      </ScrollView>
    </Modal>
  );
}

const s = StyleSheet.create({
  card: { padding: 14, borderRadius: 14, borderWidth: 1, gap: 8, marginBottom: 12 },
  h: { fontSize: 18, fontWeight: '800' },
  row: { flexDirection: 'row', gap: 8, alignItems: 'center' },
  between: { flexDirection: 'row', justifyContent: 'space-between', alignItems: 'center', gap: 8, minHeight: 44 },
  dots: { flexDirection: 'row', gap: 4 },
  dot: { height: 5, borderRadius: 3 },
  q: { borderWidth: 1, borderRadius: 12, padding: 12, gap: 8 },
  opt: { borderWidth: 1, borderRadius: 10, minHeight: 44, paddingHorizontal: 12, justifyContent: 'center' },
});
