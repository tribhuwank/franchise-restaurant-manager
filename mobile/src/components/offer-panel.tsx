import { useEffect, useState } from 'react';
import { StyleSheet, View } from 'react-native';
import { Text, TextInput } from '@/components/text';
import { Btn, Choice } from '@/components/screen';
import { ApiError, api, minRedeem, money, offerAmount, pointValue, type Customer, type Discount, type OfferFields, type Outlet } from '@/lib/api';
import { useT } from '@/lib/i18n';
import { has } from '@/lib/nav';
import { store } from '@/lib/store';
import { useSession } from '@/lib/session';
import { radius, useColors } from '@/lib/theme';

export type OfferState = { discountId?: number; phone: string; name: string; member: Customer | null; usePoints: boolean };
export const emptyOffer: OfferState = { phone: '', name: '', member: null, usePoints: false };

/** Today's offers for an outlet, cached so the till still has them offline. */
export function useDiscounts(outlet: Outlet | null) {
  const [list, setList] = useState<Discount[]>([]);
  const outletId = outlet && has(outlet, 'Regulars') ? outlet.id : undefined;
  useEffect(() => {
    if (!outletId) return;
    const key = `franchise.discounts.${outletId}`;
    store.get<Discount[]>(key).then(d => { if (d) setList(d); });
    api.discounts(outletId).then(d => { setList(d); store.set(key, d); }).catch(() => {});
  }, [outletId]);
  return list;
}

/** Works out the discount the server will give, and the fields to send with the order. */
export function priceOffer(offer: OfferState, discounts: Discount[], menuSum: number) {
  const rule = discounts.find(d => d.id === offer.discountId);
  const ruleOff = rule ? offerAmount(rule, menuSum) ?? 0 : 0;
  const most = Math.floor((menuSum - ruleOff) / pointValue(offer.member));
  const points = offer.usePoints && offer.member ? Math.min(offer.member.points, most) : 0;
  const redeem = points >= minRedeem(offer.member) ? points : 0;
  const fields: OfferFields = {
    discountId: rule && offerAmount(rule, menuSum) !== null ? rule.id : undefined,
    customerPhone: offer.phone.trim() || undefined,
    customerName: offer.name.trim() || undefined,
    redeemPoints: redeem || undefined,
  };
  return { discount: ruleOff + redeem * pointValue(offer.member), redeem, fields, rule, ruleBlocked: rule ? offerAmount(rule, menuSum) === null : false };
}

/** Offer chips and the loyalty member's mobile number, for the POS cart and a table's bill. */
export function OfferPanel({ outlet, discounts, menuSum, offer, onChange, offline, phoneElsewhere }: {
  outlet: Outlet; discounts: Discount[]; menuSum: number; offer: OfferState; onChange: (o: OfferState) => void; offline: boolean;
  /** The customer's phone and name are typed in the delivery details instead; only their points show here. */
  phoneElsewhere?: boolean;
}) {
  const c = useColors();
  const { can } = useSession();
  const [looking, setLooking] = useState(false);
  const { t } = useT();
  const regulars = has(outlet, 'Regulars');
  const [note, setNote] = useState<string | null>(null);
  const priced = priceOffer(offer, discounts, menuSum);

  async function lookup() {
    setLooking(true);
    setNote(null);
    try { onChange({ ...offer, member: await api.member(outlet.id, offer.phone) }); }
    catch (e) {
      onChange({ ...offer, member: null, usePoints: false });
      setNote(e instanceof ApiError && e.status === 404 ? regulars ? t('New member. They join with this order and start earning points.') : t('New customer. They are saved with this order.')
        : e instanceof Error ? e.message : String(e));
    } finally { setLooking(false); }
  }

  return (
    <View style={{ marginBottom: 8 }}>
      {discounts.length > 0 && <Text style={[s.label, { color: c.ink }]}>{t('Offer')}</Text>}
      <View style={[s.row, { flexWrap: 'wrap' }]}>
        {discounts.map(d => {
          const on = offer.discountId === d.id;
          const locked = d.managerOnly && !can('Manager');
          return (
            <Choice key={d.id} on={on} label={`${d.name}${locked ? ` · ${t('manager')}` : ''}`} disabled={locked} onPress={() => onChange({ ...offer, discountId: on ? undefined : d.id })} />
          );
        })}
      </View>
      {priced.ruleBlocked && priced.rule && <Text style={{ color: c.bad, marginBottom: 6 }}>
        {t('{name} needs a bill of {amount}.', { name: priced.rule.name, amount: money(priced.rule.minSpend, outlet.currency) })}</Text>}

      {!phoneElsewhere && <Text style={[s.label, { color: c.ink }]}>{t(regulars ? 'Loyalty member' : 'Customer')}</Text>}
      {!phoneElsewhere && <View style={[s.row, { alignItems: 'center' }]}>
        <TextInput value={offer.phone} onChangeText={phone => onChange({ ...offer, phone, member: null, usePoints: false })}
          placeholder={t('Mobile number')} placeholderTextColor={c.mute} keyboardType="phone-pad" accessibilityLabel={t('Member mobile number')}
          style={[s.input, { color: c.ink, borderColor: c.line, backgroundColor: c.card }]} />
        <Btn small label={looking ? '…' : t('Find')} onPress={lookup} disabled={looking || offline || offer.phone.trim().length < 10} />
      </View>}
      {offer.member ? (
        <View style={{ marginBottom: 6 }}>
          <Text style={{ color: c.ink }}>{offer.member.name ?? t(regulars ? 'Member' : 'Customer')} · {!regulars ? t('{n} visits', { n: offer.member.visits }) : t('{points} points · {visits} visits', { points: offer.member.points, visits: offer.member.visits })}</Text>
          {regulars && offer.member.canRedeem && (
            <Choice toggle on={offer.usePoints} label={offer.usePoints ? t('Using {n} points ({amount} off)', { n: priced.redeem, amount: money(priced.redeem * pointValue(offer.member), outlet.currency) }) : t('Use points')} onPress={() => onChange({ ...offer, usePoints: !offer.usePoints })} />
          )}
          {regulars && <Choice toggle on={!!offer.member.marketingOptIn} label={offer.member.marketingOptIn ? t('Gets offers by SMS ✓') : t('Ask: offers by SMS?')} disabled={offline} onPress={() => api.setMarketing(outlet.id, offer.member!.id, !offer.member!.marketingOptIn).then(m => onChange({ ...offer, member: m })).catch(() => {})} />}
          {offer.usePoints && priced.redeem === 0 && <Text style={{ color: c.mute }}>{t('The bill is too small to use {n} points.', { n: minRedeem(offer.member) })}</Text>}
        </View>
      ) : !phoneElsewhere && offer.phone.trim() !== '' && (
        <>
          {note && <Text style={{ color: c.mute, marginBottom: 6 }}>{note}</Text>}
          <TextInput value={offer.name} onChangeText={name => onChange({ ...offer, name })} placeholder={t('Name (optional)')} placeholderTextColor={c.mute}
            accessibilityLabel={t('Member name')} style={[s.input, { color: c.ink, borderColor: c.line, backgroundColor: c.card, marginBottom: 6 }]} />
        </>
      )}
      {priced.discount > 0 && <Text style={{ color: c.ok, fontWeight: '600' }}>{t('Discount {amount}', { amount: money(priced.discount, outlet.currency) })}</Text>}
    </View>
  );
}

const s = StyleSheet.create({
  label: { fontWeight: '600', marginBottom: 6, marginTop: 6 },
  row: { flexDirection: 'row', gap: 8, marginBottom: 6 },
  input: { flex: 1, minHeight: 48, borderWidth: 1, borderRadius: radius.control, paddingHorizontal: 12, fontSize: 16 },
});
