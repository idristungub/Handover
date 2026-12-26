const board = document.getElementById("board");

Vue.createApp({
  data() {
    return {
      tickets: [],
      search: "",
      show: "all",
      error: "",
      detailsUrl: board.dataset.details,
      priorities: { 1: "High", 2: "Medium", 3: "Low" },
    };
  },
  computed: {
    // Vue works these out again whenever the tickets, search or filter change.
    shown() {
      const text = this.search.trim().toLowerCase();
      return this.tickets.filter((t) =>
        (!text || `${t.ticketId} ${t.title} ${t.clientName}`.toLowerCase().includes(text)) &&
        (this.show === "all" ||
          (this.show === "overdue" && t.isOverdue) ||
          (this.show === "ours" && !t.isWaiting) ||
          (this.show === "waiting" && t.isWaiting)));
    },
    overdueCount() {
      return this.tickets.filter((t) => t.isOverdue).length;
    },
  },
  methods: {
    async load() {
      try {
        const response = await fetch(board.dataset.url);
        if (response.redirected) return location.reload(); // Logged out: reloading shows the login page.
        if (!response.ok) throw new Error();
        this.tickets = await response.json();
        this.error = "";
      } catch {
        this.error = "The list could not be updated, so it may be out of date. Trying again shortly.";
      }
    },
  },
  mounted() {
    this.load();
    setInterval(this.load, 30000);
  },
}).mount(board);
