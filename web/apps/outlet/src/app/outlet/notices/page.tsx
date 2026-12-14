"use client";
import { call } from "@ng/ui/api";
import { Empty, Loading, PageHead, Pill, useLoad, useToast, when } from "@ng/ui/outlet-kit";
import { useOutletScope } from "@ng/ui/outlet-scope";

type Notice = { id: number; title: string; body: string; for: string; urgent: boolean; showUntil: string | null; from: string; at: string; read: boolean };

/** Messages from head office: price changes, reminders, holiday plans. Mark each one read so head office knows it landed. */
export default function NoticesPage() {
  const scope = useOutletScope();
  const id = scope.outletId;
  const list = useLoad<Notice[]>(id ? `/api/outlets/${id}/notices` : null, 120_000);
  const toast = useToast();
  if (scope.unlinked) return <p className="err">Your account isn&apos;t linked to an outlet. Ask head office to set your outlet.</p>;
  const read = (n: Notice) => call(`/api/outlets/${id}/notices/${n.id}/read`, { method: "POST" }).then(() => { toast.show("Marked as read"); list.reload(); }).catch(toast.fail);
  const unread = list.data?.filter(n => !n.read) ?? [];
  return (
    <>
      <PageHead title="Notices" sub="Messages from head office. Mark each one read so they know it reached you." />
      {!list.data ? (list.error ? <p className="err">{list.error}</p> : <Loading />) : list.data.length === 0 ? (
        <div className="o-card"><Empty icon="Megaphone" title="No notices">When head office sends one, it shows here and on the bell at the top.</Empty></div>
      ) : (
        <div className="o-list">
          {[...unread, ...list.data.filter(n => n.read)].map(n => (
            <article key={n.id} className={`o-card${n.urgent && !n.read ? " o-item urgent" : ""}`} style={{ display: "grid", gap: 8, opacity: n.read ? .75 : 1 }}>
              <div className="o-card-head" style={{ margin: 0 }}>
                <div><h2>{n.title}</h2><p>{n.from} · {when(n.at)} · {n.for}{n.showUntil ? ` · until ${n.showUntil}` : ""}</p></div>
                <div className="o-head-actions">{n.urgent && <Pill tone="bad">Urgent</Pill>}{n.read ? <Pill tone="ok">Read</Pill> : <button type="button" className="o-btn primary small" onClick={() => read(n)}>Mark as read</button>}</div>
              </div>
              <p style={{ margin: 0, whiteSpace: "pre-wrap", lineHeight: 1.5 }}>{n.body}</p>
            </article>
          ))}
        </div>
      )}
      {toast.node}
    </>
  );
}
