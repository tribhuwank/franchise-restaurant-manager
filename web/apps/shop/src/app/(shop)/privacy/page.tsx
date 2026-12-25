"use client";
import Link from "next/link";
import { BrandName } from "@ng/ui/brand-boot";
import { useAbout } from "@/lib/about";
import { ComplaintPeople } from "../contacts";

/**
 * Privacy notice for the website, the customer app and the staff app (Google Play asks for a link, and for one where accounts can be deleted: /account).
 * A draft: have it checked before going live. How long things are kept comes from the Settings page, and OldData.cs on the server does the removing.
 */
export default function PrivacyPage() {
  const { companies, keep } = useAbout();
  return (
    <>
      <h1>Privacy</h1>
      <p className="muted"><BrandName /> website, customer app and staff app · draft, last updated 25 December 2026</p>
      <div className="card">
        <h2>What we ask customers for, and why</h2>
        <ul>
          <li><b>Name and mobile number:</b> to take your order, call you about it and text you when it moves on.</li>
          <li><b>Delivery address, directions and a spot on the map:</b> to bring your food. We use your phone&apos;s location only when you tap to share it, and never in the background.</li>
          <li><b>What you order and how you pay:</b> to make your food, take the payment, give refunds and keep the accounts the tax law asks for. We never see your card number, UPI PIN or wallet password.</li>
          <li><b>Account password:</b> kept scrambled, so nobody here can read it. A sign-in code we text you is also kept scrambled and is deleted within two days.</li>
          <li><b>Ratings, complaints and messages:</b> to answer you and put things right.</li>
          <li><b>Points, wallet and gift cards:</b> to know what you can spend.</li>
          <li><b>Bookings, waiting lists and catering requests:</b> to keep your table or plan your event.</li>
          <li><b>Allergies and tastes</b> you tell a restaurant: so the staff can take care. Ask us to remove them at any time.</li>
          <li><b>A code for your phone or browser</b>, if you turn order notifications on: to send them. Turn them off in your phone or browser settings.</li>
        </ul>
        <p>We use these details only for this. You can order without an account. Your basket, address and recent orders are also kept on your own phone or browser.</p>
        <h2>Offers</h2>
        <p>We send offers only if you said yes to them. That is separate from messages about your order. Every offer by SMS has a link to stop them.</p>
        <h2>What we keep about staff and riders</h2>
        <ul>
          <li><b>Staff:</b> name, role, restaurant, work times, the phone&apos;s location at the moment of clocking in, training results and pay.</li>
          <li><b>Riders:</b> the phone&apos;s location while they have a delivery and the app is open. The customer sees the rider&apos;s first name, position and phone number until the delivery is over.</li>
          <li><b>Photos</b> taken for hygiene checklists.</li>
        </ul>
        <h2>Who sees it</h2>
        <p>The restaurant you order from, its rider, and our head office. The payment service you choose (eSewa, Khalti, Fonepay or Razorpay) gets what it needs to take the payment. Notifications go through the maker of your phone or browser, such as Google or Apple. Map pictures come from OpenStreetMap, which sees the area you look at. We don&apos;t sell your details. We show them to the authorities only when the law says we must.</p>
        <h2>AI help</h2>
        <p>Some restaurants use an AI model to help staff draft replies to complaints, choose dishes to suggest and read sales reports. It may be given your first name, what you wrote to us, and what you like and usually order, but not your phone number. It is never asked about allergies. A person reads every reply before it is sent, and the app doesn&apos;t keep the questions or the AI&apos;s answers.</p>
        <h2>How long we keep it</h2>
        <ul>
          <li>A rider&apos;s position: one day.</li>
          <li>Your spot on the map and directions for the rider: {keep.spotsDays} days after the order.</li>
          <li>Texts we sent, bookings and waiting lists: {keep.messagesDays} days.</li>
          <li>Your name, number and address on orders and complaints: {keep.contactYears} years, because the law asks sellers to keep records.</li>
          <li>Your account and saved addresses: until you delete them.</li>
          <li>Tax invoices: as long as tax law asks, even after you delete your account.</li>
        </ul>
        <h2>Your rights</h2>
        <p>You can ask to see, correct or delete your details, take back a yes, or complain about how we used them. We answer within 30 days. Contact:</p>
        <ComplaintPeople companies={companies} />
        <h2>Delete your account</h2>
        <p>You can delete your <BrandName /> account yourself, in the app or on <a href="/account#delete">your account page</a>. That also removes your name, number and address from the orders you placed with it. Bills stay for as long as tax law requires. If you can&apos;t sign in, ask the person above.</p>
        <h2>Children</h2>
        <p>Accounts are for people who are 18 or older. Younger people need a parent to order for them.</p>
        <h2>Keeping it safe</h2>
        <p>What you send us is encrypted on its way, and staff see only what their job needs. If your details ever leak, we tell you and the authorities what happened and what to do.</p>
      </div>
      <p className="muted"><Link href="/terms">Terms</Link> · <Link href="/about">Who we are</Link></p>
    </>
  );
}
