import { BrandName } from "@ng/ui/brand-boot";

/** Privacy notice for the website and the staff app (Google Play asks for a link). A draft: have it checked before going live. */
export default function PrivacyPage() {
  return (
    <>
      <h1>Privacy</h1>
      <p className="muted"><BrandName /> · draft, last updated 13 December 2026</p>
      <div className="card">
        <h2>What we keep</h2>
        <ul>
          <li><b>Customers:</b> your name, mobile number and delivery addresses, your orders and payments, ratings, complaints, loyalty points, wallet and gift card balances.</li>
          <li><b>Staff:</b> name, role, outlet, rota, clock-ins (with the phone&apos;s location at the moment you tap Clock in), training results and pay records.</li>
          <li><b>Riders:</b> the phone&apos;s location while on a delivery shift, so customers and the outlet can follow the order.</li>
          <li><b>Photos</b> taken for hygiene checklists.</li>
        </ul>
        <h2>Why</h2>
        <p>To take and deliver orders, take payments, keep the accounts and tax records the law requires, pay staff, and put things right when something goes wrong. Offers by SMS are sent only if you said yes, and every message has a link to stop them.</p>
        <h2>Who sees it</h2>
        <p>Our outlets and head office. Payment providers (eSewa, Khalti, Fonepay, Razorpay) get what they need to take a payment. We don&apos;t sell your data.</p>
        <h2>How long</h2>
        <p>Bills and accounts are kept as long as tax law requires. Other details are deleted when no longer needed, or when you ask.</p>
        <h2>Your choices</h2>
        <p>Ask any outlet, or head office, to see, correct or delete your details.</p>
      </div>
    </>
  );
}
