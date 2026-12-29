"use client";

import { CheckCircle2, Eye, FileText, Search, Trash2, XCircle } from "lucide-react";
import { useEffect, useMemo, useState } from "react";
import {
    approveQuestionnaire,
    deleteQuestionnaire,
    fetchAdminQuestionnaires,
    rejectQuestionnaire,
} from "@hooks/HookQuestionnaire";
import type { AdminQuestionnaire } from "@hooks/HookQuestionnaire";
import Modal from "../Modal";
import PlayerAvatar from "../PlayerAvatar";
import Pagination from "./Pagination";
import style from "./adminNav.module.css";

const getDescription = (request: AdminQuestionnaire) => request.description ?? request.discription ?? "";

const normalizeStatus = (status: string) => status.toLowerCase();

const getStatusLabel = (status: string) => {
    const normalizedStatus = normalizeStatus(status);

    if (normalizedStatus === "approved") return "Одобрена";
    if (normalizedStatus === "reject" || normalizedStatus === "rejected") return "Отклонена";

    return "На рассмотрении";
};

const getStatusClass = (status: string) => {
    const normalizedStatus = normalizeStatus(status);

    if (normalizedStatus === "approved") return style.approvedBadge;
    if (normalizedStatus === "reject" || normalizedStatus === "rejected") return style.rejectedBadge;

    return style.pendingBadge;
};

const shortId = (id: string) => (id.length > 8 ? id.slice(0, 8) : id);

const getApplicantName = (request: AdminQuestionnaire) => request.userName?.trim() || shortId(request.userId);

export default function AdminSideRequest() {
    const [requests, setRequests] = useState<AdminQuestionnaire[]>([]);
    const [selectedIds, setSelectedIds] = useState<string[]>([]);
    const [activeRequest, setActiveRequest] = useState<AdminQuestionnaire | null>(null);
    const [search, setSearch] = useState("");
    const [page, setPage] = useState(1);
    const [pageSize, setPageSize] = useState(10);
    const [message, setMessage] = useState("");
    const [retry, setRetry] = useState(0);
    const [failed, setFailed] = useState(false);
    const [isLoading, setIsLoading] = useState(true);
    const [statusFilter, setStatusFilter] = useState("all");

    useEffect(() => {
        const loadRequests = async () => {
            setIsLoading(true);
            const response = await fetchAdminQuestionnaires();

            setRequests(response.data ?? []);
            setFailed(!response.data);
            setMessage(response.data ? "" : "Не удалось загрузить заявки.");
            setIsLoading(false);
        };

        loadRequests();
    }, [retry]);

    useEffect(() => {
        const syncHashFilter = () => {
            const hash = window.location.hash;

            if (hash === "#new") {
                setStatusFilter("new");
                return;
            }

            if (hash === "#approved") {
                setStatusFilter("approved");
                return;
            }

            if (hash === "#rejected") {
                setStatusFilter("rejected");
                return;
            }

            setStatusFilter("all");
        };

        syncHashFilter();
        window.addEventListener("hashchange", syncHashFilter);

        return () => window.removeEventListener("hashchange", syncHashFilter);
    }, []);

    const filteredRequests = useMemo(() => {
        const normalizedSearch = search.trim().toLowerCase();

        return requests
            .filter((request) => {
                const status = normalizeStatus(request.status);

                if (statusFilter === "new") return status === "pending";
                if (statusFilter === "approved") return status === "approved";
                if (statusFilter === "rejected") return status === "reject" || status === "rejected";

                return true;
            })
            .filter((request) => {
                if (!normalizedSearch) return true;

                return `${request.userName ?? ""} ${request.userId} ${request.id} ${getDescription(request)}`
                    .toLowerCase()
                    .includes(normalizedSearch);
            });
    }, [requests, search, statusFilter]);

    const visibleRequests = filteredRequests.slice((page - 1) * pageSize, page * pageSize);
    const pageCount = Math.max(1, Math.ceil(filteredRequests.length / pageSize));
    const selectedCount = selectedIds.length;
    const pendingCount = requests.filter((request) => normalizeStatus(request.status) === "pending").length;

    useEffect(() => {
        setPage(1);
        setSelectedIds((currentIds) =>
            currentIds.filter((id) => filteredRequests.some((request) => request.id === id)),
        );
    }, [filteredRequests]);

    useEffect(() => {
        setPage((currentPage) => Math.min(currentPage, pageCount));
    }, [pageCount]);

    const toggleRequest = (id: string) => {
        setSelectedIds((currentIds) =>
            currentIds.includes(id) ? currentIds.filter((currentId) => currentId !== id) : [...currentIds, id],
        );
    };

    const toggleVisible = () => {
        const visibleIds = visibleRequests.map((request) => request.id);
        const isEveryVisibleSelected = visibleIds.every((id) => selectedIds.includes(id));

        setSelectedIds((currentIds) => {
            if (isEveryVisibleSelected) {
                return currentIds.filter((id) => !visibleIds.includes(id));
            }

            return Array.from(new Set([...currentIds, ...visibleIds]));
        });
    };

    const [saving, setSaving] = useState(false);
    const applySelected = async (value: "Approved" | "Reject" | "Delete") => {
        if (saving || selectedIds.length === 0) return;
        if (value === "Delete" && !window.confirm("Удалить выбранные заявки (" + selectedCount + ")?")) return;
        const action =
            value === "Approved"
                ? approveQuestionnaire
                : value === "Reject"
                  ? rejectQuestionnaire
                  : deleteQuestionnaire;
        setSaving(true);
        const results = await Promise.all(selectedIds.map(async (id) => ({ id, ...(await action(id)) })));
        const successful = results.filter((r) => r.status >= 200 && r.status < 300);
        const completed = new Map(successful.map((r) => [r.id, r.data]));
        setRequests((current) =>
            value === "Delete"
                ? current.filter((item) => !completed.has(item.id))
                : current.map((item) => {
                      if (!completed.has(item.id)) return item;
                      const actual = completed.get(item.id);
                      const status = ["Approved", "Reject", "Rejected", "Pending"].includes(actual)
                          ? actual
                          : value;
                      return { ...item, status };
                  }),
        );
        setSelectedIds((ids) => ids.filter((id) => !completed.has(id)));
        setMessage(
            successful.length === results.length ? "Изменения сохранены." : "Часть заявок не удалось обработать.",
        );
        setSaving(false);
    };

    return (
        <>
            <section className={style.page}>
                <header className={style.header}>
                    <div>
                        <span className={style.kicker}>Админ-панель</span>
                        <h1>Заявки на проходку</h1>
                        <p>Проверка анкет игроков, массовое одобрение, отклонение и удаление.</p>
                    </div>

                    <div className={style.stats}>
                        <div>
                            <strong>{requests.length}</strong>
                            <span>всего</span>
                        </div>
                        <div>
                            <strong>{pendingCount}</strong>
                            <span>новых</span>
                        </div>
                    </div>
                </header>

                {selectedCount > 0 && (
                    <div className={style.actionsBar}>
                        <button
                            className={style.action}
                            type="button"
                            onClick={() => applySelected("Approved")}
                            disabled={saving}
                        >
                            <CheckCircle2 size={18} />
                            Принять
                        </button>
                        <button
                            className={style.action}
                            type="button"
                            onClick={() => applySelected("Reject")}
                            disabled={saving}
                        >
                            <XCircle size={18} />
                            Отклонить
                        </button>
                        <button
                            className={style.action}
                            type="button"
                            onClick={() => applySelected("Delete")}
                            disabled={saving}
                        >
                            <Trash2 size={18} />
                            Удалить
                        </button>
                    </div>
                )}
                <div className={style.toolbar}>
                    <label className={style.searchBox}>
                        <Search size={19} />
                        <input
                            value={search}
                            onChange={(event) => setSearch(event.target.value)}
                            placeholder="Ник, ID или описание"
                            aria-label="Поиск заявок"
                            type="search"
                        />
                    </label>
                    <select
                        aria-label="Статус заявки"
                        value={statusFilter}
                        onChange={(event) => {
                            window.location.hash = event.target.value;
                            setStatusFilter(event.target.value);
                        }}
                    >
                        <option value="all">Все заявки</option>
                        <option value="new">Новые</option>
                        <option value="approved">Одобренные</option>
                        <option value="rejected">Отклонённые</option>
                    </select>
                    {failed && (
                        <button className={style.action} type="button" onClick={() => setRetry((n) => n + 1)}>
                            Повторить
                        </button>
                    )}
                    <span className={style.toolbarStatus} role="status">
                        {isLoading ? "Загрузка..." : `${message} Выбрано: ${selectedCount}`}
                    </span>
                </div>

                <div className={style.list}>
                    {!!visibleRequests.length && (
                        <label className={style.selectAllRow}>
                            <input
                                type="checkbox"
                                disabled={saving}
                                checked={visibleRequests.every((request) => selectedIds.includes(request.id))}
                                onChange={toggleVisible}
                            />
                            Выбрать заявки на этой странице
                        </label>
                    )}

                    {visibleRequests.map((request) => (
                        <article className={style.requestRow} key={request.id}>
                            <input
                                className={style.rowCheckbox}
                                type="checkbox"
                                disabled={saving}
                                checked={selectedIds.includes(request.id)}
                                onChange={() => toggleRequest(request.id)}
                                aria-label={`Выбрать заявку ${request.id}`}
                            />

                            <PlayerAvatar minecraftUsername={request.minecraftUsername} avatarIco={request.avatarIco} />

                            <button
                                className={style.requestMain}
                                type="button"
                                onClick={() => setActiveRequest(request)}
                            >
                                <span>
                                    Заявка #{shortId(request.id)}
                                    <em className={getStatusClass(request.status)}>
                                        {getStatusLabel(request.status)}
                                    </em>
                                </span>
                                <small>
                                    Игрок: {getApplicantName(request)} · Возраст: {request.age} · Minecraft:{" "}
                                    {request.playingTime}
                                </small>
                            </button>

                            <div className={style.requestMeta}>
                                <span>Строительство: {request.buildingLevel}/10</span>
                                <span>Адекватность: {request.adequacyLevel}/10</span>
                            </div>

                            <button
                                className={style.action}
                                type="button"
                                onClick={() => setActiveRequest(request)}
                            >
                                <Eye size={18} />
                                Смотреть
                            </button>
                        </article>
                    ))}

                    {!isLoading && !failed && !filteredRequests.length && (
                        <div className={style.emptyState}>
                            <FileText size={34} />
                            <p>Заявки не найдены.</p>
                        </div>
                    )}

                    <Pagination
                        count={filteredRequests.length}
                        page={page}
                        pageSize={pageSize}
                        setPage={setPage}
                        setPageSize={setPageSize}
                    />
                </div>
            </section>

            {activeRequest && (
                <Modal
                    isOpen
                    label="Предпросмотр заявки"
                    className={style.previewModal}
                    onClose={() => setActiveRequest(null)}
                >
                    <header className={style.previewHeader}>
                        <PlayerAvatar minecraftUsername={activeRequest.minecraftUsername} avatarIco={activeRequest.avatarIco} />
                        <div>
                            <span className={style.kicker}>Предпросмотр заявки</span>
                            <h2>Заявка #{shortId(activeRequest.id)}</h2>
                            <p>
                                Пользователь: {getApplicantName(activeRequest)} · ID: {activeRequest.userId}
                            </p>
                        </div>
                    </header>

                    <div className={style.previewGrid}>
                        <div>
                            <span>Никнейм</span>
                            <strong>{getApplicantName(activeRequest)}</strong>
                        </div>
                        <div>
                            <span>Статус</span>
                            <strong>{getStatusLabel(activeRequest.status)}</strong>
                        </div>
                        <div>
                            <span>Возраст</span>
                            <strong>{activeRequest.age}</strong>
                        </div>
                        <div>
                            <span>Опыт Minecraft</span>
                            <strong>{activeRequest.playingTime}</strong>
                        </div>
                        <div>
                            <span>Правила прочитаны</span>
                            <strong>{activeRequest.acceptRule ? "Да" : "Нет"}</strong>
                        </div>
                        <div>
                            <span>Играл на RP серверах</span>
                            <strong>{activeRequest.playingServer ? "Да" : "Нет"}</strong>
                        </div>
                        <div>
                            <span>Лицензия Minecraft</span>
                            <strong>{activeRequest.licenseMinecraft ? "Да" : "Нет"}</strong>
                        </div>
                        <div>
                            <span>Строительство</span>
                            <strong>{activeRequest.buildingLevel}/10</strong>
                        </div>
                        <div>
                            <span>Адекватность</span>
                            <strong>{activeRequest.adequacyLevel}/10</strong>
                        </div>
                    </div>

                    <div className={style.descriptionBlock}>
                        <span>Чем игрок планирует заниматься на сервере</span>
                        <p>{getDescription(activeRequest) || "Описание не заполнено."}</p>
                    </div>
                </Modal>
            )}
        </>
    );
}
