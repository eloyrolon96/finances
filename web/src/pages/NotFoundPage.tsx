import { Link } from "react-router";
import { Title } from "../components/Title";

export function NotFoundPage() {
  return (
    <>
      <Title>Page not found</Title>
      <p>This address does not exist.</p>
      <p>
        <Link to="/accounts">Go to your accounts</Link>
      </p>
    </>
  );
}
