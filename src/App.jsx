import { useEffect, useMemo, useState } from "react";
import "./App.css";

const API_BASE_URL = "https://localhost:7155/api";

const CATEGORY_CODES = { Aircraft: "AC", Helicopter: "HC" };
const SUBCATEGORY_CODES = {
  Takeoff: "TKO",
  Landing: "LND",
  "In-flight": "INF",
  "Crash/Incident": "CRS",
  Airshow: "ASH",
  Rescue: "RES",
  "Cockpit view": "CPT",
  Other: "OTH",
};

function squawkCode(category, subCategory) {
  const catCode = CATEGORY_CODES[category] || "XX";
  const subCode = SUBCATEGORY_CODES[subCategory] || "GEN";
  return catCode + "-" + subCode;
}

function VideoThumbnail(props) {
  const v = props.video;
  if (v.thumbnailUrl) {
    return <img src={v.thumbnailUrl} alt={v.title} loading="lazy" />;
  }
  return (
    <div className="thumb-placeholder">
      <span>{v.category === "Helicopter" ? "H" : "A"}</span>
    </div>
  );
}

function VideoCard(props) {
  const v = props.video;
  const catClass = v.category ? v.category.toLowerCase() : "";
  const pillClass = v.status === "Failed" ? "failed" : "ok";

 return (
<a    
      href={v.sourceUrl}
      target="_blank"
      rel="noreferrer"
      className={"card cat-" + catClass}
    >
      <div className="card-thumb">
        <VideoThumbnail video={v} />
        <span className="squawk">{squawkCode(v.category, v.subCategory)}</span>
        <span className={"status-pill " + pillClass}>{v.status}</span>
      </div>
      <div className="card-body">
        <h3 title={v.title}>{v.title}</h3>
        <div className="card-meta">
          <span>{v.category}</span>
          <span className="dot-sep">.</span>
          <span>{v.subCategory}</span>
        </div>
      </div>
    </a>
  );
}

function App() {
  const [videos, setVideos] = useState([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState(null);
  const [categoryFilter, setCategoryFilter] = useState("");
  const [subCategoryFilter, setSubCategoryFilter] = useState("");

  useEffect(() => {
    fetchVideos();
  }, [categoryFilter, subCategoryFilter]);

  async function fetchVideos() {
    setLoading(true);
    setError(null);
    try {
      const params = new URLSearchParams();
      if (categoryFilter) params.append("category", categoryFilter);
      if (subCategoryFilter) params.append("subCategory", subCategoryFilter);
      const query = params.toString();
      const url = query
        ? API_BASE_URL + "/videos?" + query
        : API_BASE_URL + "/videos";
      const response = await fetch(url);
      if (!response.ok) {
        throw new Error("API returned status " + response.status);
      }
      const data = await response.json();
      setVideos(data);
    } catch (err) {
      setError(err.message);
    } finally {
      setLoading(false);
    }
  }

  const stats = useMemo(() => {
    const aircraft = videos.filter(function (v) {
      return v.category === "Aircraft";
    }).length;
    const helicopter = videos.filter(function (v) {
      return v.category === "Helicopter";
    }).length;
    const subcats = new Set(
      videos.map(function (v) {
        return v.subCategory;
      })
    ).size;
    return { aircraft: aircraft, helicopter: helicopter, subcats: subcats };
  }, [videos]);

  const subCategoryOptions = useMemo(() => {
    const unique = new Set(
      videos.map(function (v) {
        return v.subCategory;
      })
    );
    return Array.from(unique).sort();
  }, [videos]);

  let content = null;
  if (loading) {
    content = <p className="status-text">Scanning for signals...</p>;
  } else if (error) {
    content = <p className="status-text error">Connection error: {error}</p>;
  } else if (videos.length === 0) {
    content = <p className="status-text">No signals match this filter.</p>;
  } else {
    content = (
      <section className="grid">
        {videos.map(function (v) {
          return <VideoCard key={v.id} video={v} />;
        })}
      </section>
    );
  }

  return (
    <div className="app">
      <div className="scanline"></div>

      <header className="header">
        <div className="header-left">
          <span className="pulse-dot"></span>
          <span className="live-label">LIVE FEED</span>
        </div>
        <div className="header-center">
          <h1>Aircraft and Helicopter Video Intelligence</h1>
          <p className="subtitle">Automated collection and classification pipeline</p>
        </div>
      </header>

      <section className="stats-strip">
        <div className="stat-panel accent-aircraft">
          <span className="stat-value">{stats.aircraft}</span>
          <span className="stat-label">Aircraft</span>
        </div>
        <div className="stat-panel accent-helicopter">
          <span className="stat-value">{stats.helicopter}</span>
          <span className="stat-label">Helicopter</span>
        </div>
        <div className="stat-panel">
          <span className="stat-value">{stats.subcats}</span>
          <span className="stat-label">Categories</span>
        </div>
      </section>

      <section className="controls">
        <div className="segmented">
          <button
            className={"segment " + (categoryFilter === "" ? "active" : "")}
            onClick={function () {
              setCategoryFilter("");
              setSubCategoryFilter("");
            }}
          >
            All
          </button>
          <button
            className={"segment " + (categoryFilter === "Aircraft" ? "active" : "")}
            onClick={function () {
              setCategoryFilter("Aircraft");
              setSubCategoryFilter("");
            }}
          >
            Aircraft
          </button>
          <button
            className={"segment " + (categoryFilter === "Helicopter" ? "active" : "")}
            onClick={function () {
              setCategoryFilter("Helicopter");
              setSubCategoryFilter("");
            }}
          >
            Helicopter
          </button>
        </div>

        <select
          className="subcat-select"
          value={subCategoryFilter}
          onChange={function (e) {
            setSubCategoryFilter(e.target.value);
          }}
        >
          <option value="">All footage types</option>
          {subCategoryOptions.map(function (s) {
            return (
              <option key={s} value={s}>
                {s}
              </option>
            );
          })}
        </select>
      </section>

      {content}
    </div>
  );
}

export default App;