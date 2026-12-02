def paginated_response(data: list[dict], total: int, page: int, size: int) -> dict:
    return {
        "data": data,
        "pagination": {
            "page": page,
            "page_size": size,
            "total": total,
            "total_pages": (total + size - 1) // size if total else 0,
        },
    }

